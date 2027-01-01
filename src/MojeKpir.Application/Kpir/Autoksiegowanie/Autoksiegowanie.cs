using FluentValidation;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

public interface IAutoksiegowanieRepository
{
    void Add(AutoksiegowanieDokumentu rekord);

    Task<AutoksiegowanieDokumentu?> GetAsync(AutoksiegowanieId id, CancellationToken cancellationToken);

    Task<AutoksiegowanieDokumentu?> ZnajdzAsync(Guid dokumentId, string regula, CancellationToken cancellationToken);

    /// <summary>Numery dokumentów i adresy ich ekranów.</summary>
    Task<IReadOnlyDictionary<Guid, DokumentRekordu>> DokumentyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Rekordy (opcjonalnie jednego statusu) od najnowszej zmiany; <paramref name="limit"/> to górna granica wierszy.</summary>
    Task<IReadOnlyList<AutoksiegowanieDokumentu>> ListAsync(StatusAutoksiegowania? status, int limit, CancellationToken cancellationToken);
}

public sealed record DokumentRekordu(string Numer, string Link);

public sealed record AutoksiegowanieDto(
    Guid Id, Guid DokumentId, string Regula, string Status, string? KodPowodu, Guid? WpisId, DateOnly? DataZdarzenia, int LiczbaProb,
    DateTimeOffset UtworzonoO, DateTimeOffset ZmienionoO, string? Link = null, bool BezMetodyKasowej = false, string? Powod = null, string? Dokument = null, string? LinkDokumentu = null, bool WyborMetodyKasowej = false)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => AutoksiegowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static AutoksiegowanieDto Z(AutoksiegowanieDokumentu r) => new(
        r.Id.Value, r.DokumentId, r.Regula, r.Status.ToString(), r.KodPowodu, r.WpisId, r.DataZdarzenia, r.LiczbaProb, r.UtworzonoO, r.ZmienionoO, BezMetodyKasowej: r.BezMetodyKasowej, WyborMetodyKasowej: AutoksiegowanieDokumentow.WyborMetodyKasowej(r));

    /// <summary>Rekordy z adresem ekranu zapisu: księgi KPiR albo innej ewidencji, do której trafił dokument.</summary>
    internal static async Task<IReadOnlyList<AutoksiegowanieDto>> ZLinkamiAsync(
        IReadOnlyList<AutoksiegowanieDokumentu> rekordy, IWpisKpirRepository wpisy, IEnumerable<ICelKsiegowania> cele, CancellationToken ct)
    {
        var ids = rekordy.Where(r => r.WpisId is not null).Select(r => r.WpisId!.Value).ToList();
        var linki = (await wpisy.GetManyAsync(ids, ct).ConfigureAwait(false)).ToDictionary(w => w.Id.Value, w => $"/kpir/zapis/{w.Id.Value}");
        foreach (var cel in cele)
        {
            foreach (var (id, link) in await cel.LinkiAsync([.. ids.Where(i => !linki.ContainsKey(i))], ct).ConfigureAwait(false))
            {
                linki[id] = link;
            }
        }

        return [.. rekordy.Select(r => Z(r) with { Link = r.WpisId is { } id ? linki.GetValueOrDefault(id) : null })];
    }
}

public static class AutoksiegowanieSupport
{
    public const string TypZasobu = "autoksiegowanie-kpir";
    public const string KodMetodaKasowa = "kpir.autoksiegowanie_metoda_kasowa";
    public const string KodBrakReguly = "kpir.autoksiegowanie_brak_reguly";
    public const string KodWycofane = "kpir.autoksiegowanie_wycofane";
    public const int MaksLista = 200;
    public static readonly Error NieIstnieje = Error.NotFound("kpir.autoksiegowanie_nie_istnieje", "Rekord auto-księgowania nie istnieje.");

    internal static readonly Error BrakDokumentu = Error.NotFound("kpir.autoksiegowanie_brak_dokumentu", "Dokument źródłowy nie istnieje albo nie jest zatwierdzony.");

    /// <summary>Księga prowadzona jest w złotych — faktura walutowa wchodzi kwotami przeliczonymi po swoim kursie (art. 11a ust. 1 ustawy o PIT).</summary>
    internal static DokumentDoKsiegowania Dokument(Faktura f, IDocumentTypeDefinition typ)
    {
        var pln = f.NaZlote(f.WartoscSprzedazy);

        // Zaliczka na przyszłą sprzedaż nie jest przychodem (art. 14 ust. 3 pkt 1 ustawy o PIT), więc jej korekta też nie; przychód wykazuje faktura końcowa.
        var ksiegowany = typ.CzyKsiegowany && f.Rodzaj is RodzajFaktury.Podstawowa or RodzajFaktury.Koncowa;
        return new(
        f.Id.Value, f.TypDokumentu, typ.Agregat, typ.Kierunek, ksiegowany, f.Numer ?? string.Empty, f.DataWystawienia, f.DataSprzedazy,
        pln is null ? f.Waluta : Faktura.WalutaKrajowa, (pln ?? f.WartoscSprzedazy).Sum(s => s.Netto), (pln ?? f.WartoscSprzedazy).Sum(s => s.Vat), (pln ?? f.WartoscSprzedazy).Sum(s => s.Brutto), f.Nabywca, NumerKsef: null,
        f.Korekta is { Przyczyna: { } przyczyna } k ? new KorektaDokumentu(przyczyna.Charakter, k.DataPierwotna, k.KorygowanyNumer, f.KorygowanaFakturaId) : null);
    }
}

/// <summary>
/// Serwis auto-księgowania (ADR-074): dobiera reguły dla dokumentu, pomija metodę kasową (art. 14c), sprawdza okres księgi i tworzy zapis ROBOCZY w buforze.
/// Nie rzuca wyjątków dla przyczyn biznesowych (okres zamknięty, brak reguły/wzoru, dane dokumentu) — zapisuje je w rejestrze jako odrzucenie do ponowienia,
/// dzięki czemu outbox nie ponawia w nieskończoność. Idempotentny: para (dokument, reguła) ma najwyżej jeden zapis i jeden rekord rejestru.
/// </summary>
public sealed partial class AutoksiegowanieDokumentow(
    RejestrReguKsiegowania reguly, IMetodaKasowaRepository metodyKasowe, IOkresKpirRepository okresy, IWpisKpirRepository wpisy,
    IAutoksiegowanieRepository rejestr, IRuleSetResolver zestawy, ITenantContext tenant, IIdGenerator ids, TimeProvider time, IEnumerable<ICelKsiegowania> cele,
    ILogger<AutoksiegowanieDokumentow> logger)
{
    /// <summary>Księguje dokument wszystkimi pasującymi regułami; zwraca rekordy rejestru (nowe lub ponowione).</summary>
    public async Task<IReadOnlyList<AutoksiegowanieDokumentu>> KsiegujAsync(DokumentDoKsiegowania dokument, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        var wynik = new List<AutoksiegowanieDokumentu>();
        foreach (var regula in reguly.Dla(dokument))
        {
            if (await KsiegujRegulaAsync(regula, dokument, cancellationToken).ConfigureAwait(false) is { } rekord)
            {
                wynik.Add(rekord);
            }
        }

        return wynik;
    }

    /// <summary>Ponawia wskazaną regułę dla dokumentu (rekord musi być odrzucony).</summary>
    public async Task<Result<AutoksiegowanieDokumentu>> PonowAsync(AutoksiegowanieDokumentu rekord, DokumentDoKsiegowania dokument, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rekord);
        var mozna = rekord.MoznaPonowic();
        if (mozna.IsFailure)
        {
            return mozna.Error;
        }

        if (reguly.Znajdz(rekord.Regula) is not { } regula || !regula.Obsluguje(dokument))
        {
            return Error.BusinessRule("kpir.autoksiegowanie_brak_reguly", "Reguła księgowania nie jest już zarejestrowana lub nie dotyczy dokumentu.");
        }

        var wynik = await KsiegujRegulaAsync(regula, dokument, cancellationToken).ConfigureAwait(false);
        return wynik is null ? Error.BusinessRule("kpir.autoksiegowanie_brak_reguly", "Reguła księgowania nie dotyczy dokumentu.") : wynik;
    }

    private async Task<AutoksiegowanieDokumentu?> KsiegujRegulaAsync(IPostingRule regula, DokumentDoKsiegowania dokument, CancellationToken ct)
    {
        if (tenant.Current is not { } tenantId)
        {
            return null;
        }

        var teraz = time.GetUtcNow();
        var rekord = await rejestr.ZnajdzAsync(dokument.Id, regula.Kod, ct).ConfigureAwait(false);
        if (rekord is null)
        {
            rekord = AutoksiegowanieDokumentu.Rozpocznij(new AutoksiegowanieId(ids.NewId()), tenantId, dokument.Id, regula.Kod, teraz);
            rejestr.Add(rekord);
        }
        else if (rekord.Status != StatusAutoksiegowania.Odrzucony)
        {
            // Zdarzenie dostarczone ponownie (lub równolegle) — wynik już zapisany, nic nie robimy.
            return rekord;
        }

        // Metoda kasowa: przychód i koszt powstają przy zapłacie (art. 14c ust. 2 i art. 22 ust. 4a), zapisze je KsiegowanieKasowe.
        if (!rekord.BezMetodyKasowej && await MetodaKasowaAsync(dokument, ct).ConfigureAwait(false))
        {
            rekord.Pomin(AutoksiegowanieSupport.KodMetodaKasowa, teraz);
            return rekord;
        }

        var dane = (await zestawy.ForAsync(dokument.DataWystawienia, ct).ConfigureAwait(false)).Get(regula.KluczDanych);
        var wpisReguly = dane.IsSuccess ? dane.Value.FirstOrDefault(r => string.Equals(r.Kod, regula.Kod, StringComparison.Ordinal)) : null;
        if (wpisReguly is null)
        {
            return Odrzuc(rekord, AutoksiegowanieSupport.KodBrakReguly, null, teraz);
        }

        var data = regula.DataZdarzenia(dokument, wpisReguly);
        var daneNaDzien = (await zestawy.ForAsync(data, ct).ConfigureAwait(false)).Get(regula.KluczDanych);
        wpisReguly = daneNaDzien.IsSuccess ? daneNaDzien.Value.FirstOrDefault(r => string.Equals(r.Kod, regula.Kod, StringComparison.Ordinal)) : null;
        if (wpisReguly is null)
        {
            return Odrzuc(rekord, AutoksiegowanieSupport.KodBrakReguly, data, teraz);
        }

        foreach (var cel in cele)
        {
            if (!await cel.ObslugujeAsync(data, ct).ConfigureAwait(false))
            {
                continue;
            }

            var wynik = await cel.KsiegujAsync(dokument, regula.Kod, data, ct).ConfigureAwait(false);
            if (wynik.Blad is { } blad)
            {
                return Odrzuc(rekord, blad.Code, data, teraz);
            }

            if (wynik.WpisId is { } id)
            {
                rekord.OznaczWpis(id, data, teraz);
            }
            else
            {
                rekord.Pomin(wynik.Pominiety!, teraz);
            }

            return rekord;
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, data, ct).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return Odrzuc(rekord, otwarty.Error.Code, data, teraz);
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(zestawy, data, ct).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return Odrzuc(rekord, wzor.Error.Code, data, teraz);
        }

        var propozycja = regula.Zaproponuj(dokument, new KontekstKsiegowania(wzor.Value, wpisReguly));
        if (propozycja.IsFailure)
        {
            return Odrzuc(rekord, propozycja.Error.Code, data, teraz);
        }

        var podstawa = await KsiegaKpirSupport.PodstawaAsync(zestawy, data, propozycja.Value.Dane.PodstawaDowoduWewnetrznego, ct).ConfigureAwait(false);
        if (podstawa.IsFailure)
        {
            return Odrzuc(rekord, podstawa.Error.Code, data, teraz);
        }

        var wpis = WpisKpir.UtworzZDokumentu(
            new WpisKpirId(ids.NewId()), tenantId, wzor.Value, propozycja.Value.Dane, podstawa.Value, dokument.Id, regula.Kod, teraz);
        if (wpis.IsFailure)
        {
            return Odrzuc(rekord, wpis.Error.Code, data, teraz);
        }

        wpisy.Add(wpis.Value);
        rekord.OznaczWpis(wpis.Value.Id.Value, data, teraz);
        return rekord;
    }

    private AutoksiegowanieDokumentu Odrzuc(AutoksiegowanieDokumentu rekord, string kod, DateOnly? data, DateTimeOffset teraz)
    {
        rekord.Odrzuc(kod, data, teraz);
        LogOdrzucone(rekord.DokumentId, rekord.Regula, kod);
        return rekord;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-księgowanie dokumentu {DokumentId} regułą {Regula} odrzucone: {Kod}")]
    private partial void LogOdrzucone(Guid dokumentId, string regula, string kod);
}

/// <summary>Wystawione faktury sprzedaży jako źródło księgowania.</summary>
internal sealed class FakturyDoKsiegowania(IFakturaRepository faktury, RejestrTypowDokumentow typy) : IZrodloDokumentowKsiegowania
{
    public async Task<DokumentDoKsiegowania?> ZnajdzAsync(Guid id, CancellationToken cancellationToken) =>
        await faktury.GetAsync(new FakturaId(id), cancellationToken).ConfigureAwait(false) is { Status: StatusFaktury.Wystawiona } faktura
        && typy.Znajdz(faktura.TypDokumentu) is { } typ
            ? AutoksiegowanieSupport.Dokument(faktura, typ)
            : null;
}

/// <summary>Konsument <see cref="FakturaWystawiona"/>: faktura sprzedaży trafia do bufora KPiR (zapis roboczy) — idempotentnie, bez wyjątków dla przyczyn biznesowych.</summary>
internal sealed class FakturaWystawionaAutoksiegowanieHandler(
    ITenantContext tenant, FakturyDoKsiegowania zrodlo, AutoksiegowanieDokumentow serwis, KsiegowanieKasowe kasowe)
    : IEventHandler<FakturaWystawiona>
{
    public async Task Handle(FakturaWystawiona domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await zrodlo.ZnajdzAsync(domainEvent.FakturaId, cancellationToken).ConfigureAwait(false) is { } dokument)
        {
            await serwis.KsiegujAsync(dokument, cancellationToken).ConfigureAwait(false);
            (await kasowe.UzgodnijAsync(dokument.Korekta?.KorygowanyId ?? dokument.Id, cancellationToken).ConfigureAwait(false)).WymagajKursu();
        }
    }
}

[RequiresPermission("kpir.odczyt")]
public sealed record ListaAutoksiegowania(string? Status, int? Limit) : IQuery<IReadOnlyList<AutoksiegowanieDto>>, ITenantScoped;

public sealed class ListaAutoksiegowaniaValidator : AbstractValidator<ListaAutoksiegowania>
{
    public ListaAutoksiegowaniaValidator()
    {
        RuleFor(x => x.Status).Must(s => s is null || Enum.TryParse<StatusAutoksiegowania>(s, false, out _)).WithErrorCode("kpir.autoksiegowanie_status")
            .WithMessage("Nieznany status auto-księgowania.");
        RuleFor(x => x.Limit).InclusiveBetween(1, AutoksiegowanieSupport.MaksLista).When(x => x.Limit is not null).WithErrorCode("kpir.limit")
            .WithMessage("Limit 1–200.");
    }
}

internal sealed class ListaAutoksiegowaniaHandler(IAutoksiegowanieRepository rejestr, IWpisKpirRepository wpisy, IEnumerable<ICelKsiegowania> cele, ITranslator translator)
    : IRequestHandler<ListaAutoksiegowania, Result<IReadOnlyList<AutoksiegowanieDto>>>
{
    public async Task<Result<IReadOnlyList<AutoksiegowanieDto>>> Handle(ListaAutoksiegowania request, CancellationToken cancellationToken)
    {
        StatusAutoksiegowania? status = request.Status is null ? null : Enum.Parse<StatusAutoksiegowania>(request.Status);
        var lista = await rejestr.ListAsync(status, request.Limit ?? 50, cancellationToken).ConfigureAwait(false);
        var dokumenty = await rejestr.DokumentyAsync([.. lista.Select(r => r.DokumentId)], cancellationToken).ConfigureAwait(false);
        var wiersze = await AutoksiegowanieDto.ZLinkamiAsync(lista, wpisy, cele, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<AutoksiegowanieDto>>.Success(
        [
            .. wiersze.Select(w => w with
            {
                Powod = w.KodPowodu is { } kod ? translator.T(kod) : null,
                Dokument = dokumenty.GetValueOrDefault(w.DokumentId)?.Numer,
                LinkDokumentu = dokumenty.GetValueOrDefault(w.DokumentId)?.Link,
            }),
        ]);
    }
}

/// <summary>Ręczne ponowienie odrzuconego auto-księgowania (np. po odblokowaniu okresu albo uzupełnieniu danych reguł).</summary>
[RequiresPermission("kpir.edycja")]
public sealed record PonowAutoksiegowanie(Guid Id) : ICommand<AutoksiegowanieDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => AutoksiegowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PonowAutoksiegowanieHandler(
    IAutoksiegowanieRepository rejestr, IEnumerable<IZrodloDokumentowKsiegowania> zrodla, AutoksiegowanieDokumentow serwis)
    : IRequestHandler<PonowAutoksiegowanie, Result<AutoksiegowanieDto>>
{
    public async Task<Result<AutoksiegowanieDto>> Handle(PonowAutoksiegowanie request, CancellationToken cancellationToken)
    {
        if (await rejestr.GetAsync(new AutoksiegowanieId(request.Id), cancellationToken).ConfigureAwait(false) is not { } rekord)
        {
            return AutoksiegowanieSupport.NieIstnieje;
        }

        foreach (var zrodlo in zrodla)
        {
            if (await zrodlo.ZnajdzAsync(rekord.DokumentId, cancellationToken).ConfigureAwait(false) is { } dokument)
            {
                var wynik = await serwis.PonowAsync(rekord, dokument, cancellationToken).ConfigureAwait(false);
                return wynik.IsFailure ? wynik.Error : AutoksiegowanieDto.Z(wynik.Value);
            }
        }

        return AutoksiegowanieSupport.BrakDokumentu;
    }
}
