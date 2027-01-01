using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>Zapis kosztów ewidencji środków trwałych w księdze (bufor): kolumna z reguły <c>st.ksiegowanie_amortyzacji</c>, okres musi być otwarty.</summary>
internal sealed class ZapisKosztowSrodkow(IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly, IIdGenerator ids, TimeProvider time)
{
    internal sealed record Miejsce(DateOnly Data, WzorKpir Wzor, string PoleOpisu, string PoleKwoty);

    public async Task<Result<Miejsce>> PrzygotujAsync(DateOnly data, CancellationToken ct)
    {
        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, data, ct).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, data, ct).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var ksiegowanie = (await reguly.ForAsync(data, ct).ConfigureAwait(false)).Get(SrodkiTrwaleRuleKeys.Ksiegowanie);
        if (ksiegowanie.IsFailure)
        {
            return ksiegowanie.Error;
        }

        var opis = wzor.Value.Pola.FirstOrDefault(p => p.Grupa == GrupaPolaKpir.Opis && p.Rodzaj == RodzajPolaKpir.Tekst);
        var kolumna = wzor.Value.Pola.FirstOrDefault(p => p.Kod == ksiegowanie.Value.PoleKwoty && p.Rodzaj == RodzajPolaKpir.Kwota);
        return opis is null || kolumna is null
            ? Error.Validation("kpir.wzor_niepoprawny", "Wzór księgi nie ma pola opisu albo kolumny kosztów amortyzacji.")
            : new Miejsce(data, wzor.Value, opis.Kod, kolumna.Kod);
    }

    public Result<WpisKpir> Utworz(Miejsce miejsce, TenantId tenant, string opis, decimal kwota)
    {
        var dane = new DaneWpisuKpir(
            miejsce.Data, true, new Dictionary<string, string?> { [miejsce.PoleOpisu] = opis.Length > WpisKpir.MaksymalnaDlugoscTekstu ? opis[..WpisKpir.MaksymalnaDlugoscTekstu] : opis },
            null, new Dictionary<string, decimal> { [miejsce.PoleKwoty] = kwota });
        return WpisKpir.Utworz(new WpisKpirId(ids.NewId()), tenant, miejsce.Wzor, dane, null, time.GetUtcNow());
    }

    public void Dodaj(WpisKpir wpis) => wpisy.Add(wpis);

    public async Task<bool> IstniejeAsync(Guid? wpisId, CancellationToken ct) => wpisId is { } id && await wpisy.GetAsync(new WpisKpirId(id), ct).ConfigureAwait(false) is not null;
}

/// <summary>
/// Ujmuje w księdze niezamortyzowaną wartość zbytego środka (ADR-111). Ponowne wywołanie nie tworzy drugiego zapisu; gdy zapis usunięto z bufora, powstaje nowy.
/// Przy likwidacji <paramref name="PotwierdzamWarunki"/> oznacza, że strata jest kosztem (art. 23 ust. 1 pkt 6 i 48 ustawy o PIT) — program nie zna tych okoliczności.
/// </summary>
[RequiresPermission("srodki-trwale.edycja")]
public sealed record ZaksiegujKosztZbycia(Guid Id, bool PotwierdzamWarunki) : ICommand<SrodekTrwalyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SrodkiTrwaleSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed record KosztZbyciaDane(bool PotwierdzamWarunki = false);

internal sealed class ZaksiegujKosztZbyciaHandler(
    ISrodekTrwalyRepository srodki, ZapisKosztowSrodkow zapis, IEnumerable<IOgraniczenieAmortyzacji> ograniczenia, ITranslator translator, IKlasyfikacjaKst kst, ITenantContext tenant)
    : IRequestHandler<ZaksiegujKosztZbycia, Result<SrodekTrwalyDto>>
{
    public async Task<Result<SrodekTrwalyDto>> Handle(ZaksiegujKosztZbycia request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId || await srodki.GetAsync(new SrodekTrwalyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SrodkiTrwaleSupport.NieIstnieje;
        }

        if (await zapis.IstniejeAsync(s.WpisKpirZbyciaId, cancellationToken).ConfigureAwait(false))
        {
            return SrodekTrwalyDto.Z(s, translator, kst);
        }

        decimal? limit = null;
        foreach (var o in s.DataZbycia is null ? [] : ograniczenia)
        {
            if ((await o.DlaAsync([s], s.DataZbycia!.Value, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(s.Id.Value) is not { } ograniczenie)
            {
                continue;
            }

            // Tu ostrzeżenie (np. samochód bez karty pojazdu) zatrzymuje zapis: bez tych danych nie wiadomo, czy obowiązuje limit.
            if ((ograniczenie.Blad ?? (ograniczenie.Limit is null ? ograniczenie.Ostrzezenie : null)) is { } blad)
            {
                return Error.BusinessRule("st.koszt_zbycia_dane", translator.Translate(blad)).WithArgs(("powod", translator.Translate(blad)));
            }

            limit = ograniczenie.Limit ?? limit;
        }

        var koszt = s.KosztPrzyZbyciu(limit, request.PotwierdzamWarunki);
        if (koszt.IsFailure)
        {
            return koszt.Error;
        }

        var miejsce = await zapis.PrzygotujAsync(s.DataZbycia!.Value, cancellationToken).ConfigureAwait(false);
        if (miejsce.IsFailure)
        {
            return miejsce.Error;
        }

        var opis = translator.T("st.opis_wpisu_zbycia", new Dictionary<string, object?> { ["numer"] = s.NumerInwentarzowy, ["nazwa"] = s.Nazwa });
        var wpis = zapis.Utworz(miejsce.Value, tenantId, opis, koszt.Value);
        if (wpis.IsFailure)
        {
            return wpis.Error;
        }

        s.PowiazKosztZbycia(koszt.Value, wpis.Value.Id.Value);
        zapis.Dodaj(wpis.Value);
        return SrodekTrwalyDto.Z(s, translator, kst);
    }
}
