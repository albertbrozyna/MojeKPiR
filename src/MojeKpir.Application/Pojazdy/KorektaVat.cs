using System.Globalization;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Pojazdy;

/// <summary>Korekta jednego miesiąca; <paramref name="DoUjecia"/> — różnica między kwotą z przepisu a już ujętą w ewidencji VAT.</summary>
public sealed record KorektaVatPojazduDto(
    string Miesiac, decimal? ProcentPrzed, decimal? ProcentPo, int? PozostaloMiesiecy, int? OkresMiesiecy, bool Sprzedaz, decimal Kwota, decimal Ujeto, decimal DoUjecia);

public sealed record KorektyVatPojazduDto(bool Dotyczy, IReadOnlyList<string> Uwagi, IReadOnlyList<KorektaVatPojazduDto> Pozycje);

public sealed record KorektaVatPojazduDane(string Miesiac);

/// <summary>Korekty podatku odliczonego przy zakupie samochodu po zmianie sposobu używania albo sprzedaży (art. 90b ustawy o VAT).</summary>
[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record PobierzKorektyVatPojazdu(Guid Id) : IQuery<KorektyVatPojazduDto>, ITenantScoped;

/// <summary>Dopisuje korektę miesiąca do ewidencji zakupu VAT jako dowód wewnętrzny.</summary>
[RequiresPermission("vat.edycja")]
public sealed record UjmijKorekteVatPojazdu(Guid Id, string Miesiac) : ICommand<KorektyVatPojazduDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class UjmijKorekteVatPojazduValidator : AbstractValidator<UjmijKorekteVatPojazdu>
{
    public const string Format = "yyyy-MM";

    public UjmijKorekteVatPojazduValidator() =>
        RuleFor(x => x.Miesiac).Must(m => DateOnly.TryParseExact(m, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)).WithErrorCode("kpir.okres").WithMessage("Miesiąc w postaci RRRR-MM.");
}

/// <summary>Wylicza korekty pojazdu i zestawia je z ujętymi.</summary>
public sealed class WyliczanieKorektVatPojazdu(
    IPojazdRepository pojazdy, ISrodekTrwalyRepository srodki, RegulyPojazdowDostep dostep, IRuleSetResolver zestawy, VatKontekst vat, IBusinessCalendar kalendarz,
    ITranslator translator)
{
    private static readonly KorektyVatPojazduDto NieDotyczy = new(false, [], []);

    public async Task<Result<KorektyVatPojazduDto>> DlaAsync(Pojazd p, IReadOnlyList<KorektaVatPojazdu>? ujete, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(p);
        ujete ??= await pojazdy.KorektyVatAsync(p.Id, cancellationToken).ConfigureAwait(false);
        var dzis = kalendarz.Today();
        var reguly = await dostep.NaDzienAsync(dzis, cancellationToken).ConfigureAwait(false);
        var zasady = (await zestawy.ForAsync(dzis, cancellationToken).ConfigureAwait(false)).Get(PojazdyRuleKeys.KorektaVat);
        if (reguly.IsFailure || zasady.IsFailure)
        {
            return reguly.IsFailure ? reguly.Error : zasady.Error;
        }

        var ograniczony = reguly.Value.Rodzaje.FirstOrDefault(r => r.Kod == p.Rodzaj) is { VatOgraniczony: true };
        var wlasny = reguly.Value.Tytuly.FirstOrDefault(t => t.Kod == p.Tytul) is { SrodekTrwaly: true };

        // Kto przy zakupie nie był czynnym podatnikiem VAT, niczego nie odliczył (zmiana prawa do odliczenia to art. 91). Dzień sprzed ewidencji firmy ocenia dzisiejszy status.
        var podlega = ograniczony && wlasny
            && (await vat.CzynnyAsync(p.DataNabycia ?? p.DataOd, cancellationToken).ConfigureAwait(false) ?? await vat.CzynnyAsync(dzis, cancellationToken).ConfigureAwait(false)) == true;
        if (!podlega && ujete.Count == 0)
        {
            return NieDotyczy;
        }

        var srodek = p.SrodekTrwalyId is { } id ? await srodki.GetAsync(new SrodekTrwalyId(id), cancellationToken).ConfigureAwait(false) : null;
        var sprzedaz = srodek is { Status: StatusSrodkaTrwalego.Sprzedany } ? srodek.DataZbycia : null;
        var uwagi = new List<string>();
        IReadOnlyList<WyliczonaKorektaVat> wyliczone = [];
        if (podlega)
        {
            IReadOnlyList<WyliczonaKorektaVat> Wylicz(DateOnly data, decimal podatek, decimal wartosc, DateOnly? zbycie) =>
                KorektyVatPojazdu.Wylicz(p, new NabycieVatPojazdu(data, podatek, wartosc, zbycie), dzis, reguly.Value, zasady.Value);

            if (p is { DataNabycia: { } data, VatNabycia: { } podatek, Wartosc: { } wartosc })
            {
                wyliczone = Wylicz(data, podatek, wartosc, sprzedaz);
            }
            else if (Wylicz(p.DataNabycia ?? p.DataOd, 100m, p.Wartosc ?? decimal.MaxValue, sprzedaz).Count > 0)
            {
                uwagi.Add(translator.T("pojazd.korekta_vat.brak_danych"));
            }

            if (p.DataDo is { } koniec && sprzedaz is null && Wylicz(p.DataNabycia ?? p.DataOd, 100m, p.Wartosc ?? decimal.MaxValue, koniec).Any(w => w.Sprzedaz))
            {
                uwagi.Add(translator.T("pojazd.korekta_vat.wycofany"));
            }
        }

        List<KorektaVatPojazduDto> pozycje =
        [
            .. wyliczone.Select(w => w.Miesiac).Concat(ujete.Select(u => u.Miesiac)).Distinct().Order().Select(m =>
            {
                var zMiesiaca = wyliczone.Where(w => w.Miesiac == m).ToList();
                var (nalezna, ujeto) = (zMiesiaca.Sum(w => w.Kwota), ujete.Where(u => u.Miesiac == m).Sum(u => u.Kwota));
                return new KorektaVatPojazduDto(
                    m.ToString(UjmijKorekteVatPojazduValidator.Format, CultureInfo.InvariantCulture), zMiesiaca.FirstOrDefault()?.ProcentPrzed, zMiesiaca.LastOrDefault()?.ProcentPo,
                    zMiesiaca.FirstOrDefault()?.Pozostalo, zMiesiaca.FirstOrDefault()?.Okres, zMiesiaca.Exists(w => w.Sprzedaz), nalezna, ujeto, nalezna - ujeto);
            }),
        ];
        return new KorektyVatPojazduDto(true, uwagi, pozycje);
    }
}

internal sealed class KorektyVatPojazduHandler(
    IPojazdRepository pojazdy, WyliczanieKorektVatPojazdu wyliczanie, IVatRepository vat, VatKontekst kontekst, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<PobierzKorektyVatPojazdu, Result<KorektyVatPojazduDto>>, IRequestHandler<UjmijKorekteVatPojazdu, Result<KorektyVatPojazduDto>>
{
    /// <summary>Zapis ewidencji wskazuje korektę, a nie fakturę ani zakup.</summary>
    public const string TypDokumentu = "korekta-pojazd";

    public async Task<Result<KorektyVatPojazduDto>> Handle(PobierzKorektyVatPojazdu request, CancellationToken cancellationToken) =>
        await pojazdy.GetAsync(new PojazdId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? await wyliczanie.DlaAsync(p, null, cancellationToken).ConfigureAwait(false)
            : PojazdySupport.NieIstnieje;

    public async Task<Result<KorektyVatPojazduDto>> Handle(UjmijKorekteVatPojazdu request, CancellationToken cancellationToken)
    {
        if (await pojazdy.GetAsync(new PojazdId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PojazdySupport.NieIstnieje;
        }

        var ujete = await pojazdy.KorektyVatAsync(p.Id, cancellationToken).ConfigureAwait(false);
        var stan = await wyliczanie.DlaAsync(p, ujete, cancellationToken).ConfigureAwait(false);
        if (stan.IsFailure)
        {
            return stan.Error;
        }

        if (stan.Value.Pozycje.FirstOrDefault(x => x.Miesiac == request.Miesiac) is not { DoUjecia: not 0m } pozycja)
        {
            return Error.BusinessRule("pojazd.korekta_vat_brak", "W tym miesiącu nie ma korekty VAT do ujęcia.");
        }

        var miesiac = DateOnly.ParseExact(request.Miesiac, UjmijKorekteVatPojazduValidator.Format, CultureInfo.InvariantCulture);
        var koniec = miesiac.AddMonths(1).AddDays(-1);
        if (await kontekst.CzynnyAsync(koniec, cancellationToken).ConfigureAwait(false) != true)
        {
            return RozliczanieVat.NieCzynny;
        }

        var (tenantId, teraz, dzis) = (tenant.Current!.Value, time.GetUtcNow(), kalendarz.Today());
        var korekta = KorektaVatPojazdu.Utworz(new KorektaVatPojazduId(ids.NewId()), tenantId, p.Id, miesiac, pozycja.DoUjecia, teraz);
        var kolejna = ujete.Count(u => u.Miesiac == miesiac) + 1;
        var zapis = ZapisVat.Utworz(
            new ZapisVatId(ids.NewId()), tenantId,
            new DaneZapisuVat(
                RejestrVat.Zakup, korekta.Id.Value, TypDokumentu, $"KOREKTA VAT {p.NumerRejestracyjny} {request.Miesiac}{(kolejna > 1 ? $"/{kolejna}" : string.Empty)}", null,
                dzis < koniec ? dzis : koniec, null, [new StawkaZapisuVat(string.Empty, 0m, 0m, pozycja.DoUjecia, SrodkiTrwale: true, Korekta: true)]),
            TypDokumentu, miesiac, miesiac, null, teraz);

        // Dowód wewnętrzny, a nie faktura (broszura MF JPK_VAT (3), tab. 10: „DI” i „WEW”).
        var oznaczenia = zapis.Oznacz(new OznaczeniaJpkVat("DI", "WEW", []));
        if (oznaczenia.IsFailure)
        {
            return oznaczenia.Error;
        }

        pojazdy.Add(korekta);
        vat.Add(zapis);

        // Zmiana karty wykrywa dwa równoczesne ujęcia tego samego miesiąca.
        p.OdnotujZmianeWpisow();
        return await wyliczanie.DlaAsync(p, [.. ujete, korekta], cancellationToken).ConfigureAwait(false);
    }
}
