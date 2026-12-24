using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Klucze reguł faktury VAT (ADR-073) — wartości wyłącznie w danych <c>Reguly/Dane/vat/*.json</c> (V-07, V-25 zweryfikowane 2026-12-18 w zakresie ADR).</summary>
public static class FakturaRuleKeys
{
    public static readonly RuleKey<ZasadyFakturyVat> Zasady = new("vat.zasady_faktury");

    public static readonly RuleKey<IReadOnlyList<PodstawaZwolnieniaVat>> PodstawyZwolnien = new("vat.podstawy_zwolnien");

    /// <summary>Rodzaje sprzedaży zagranicznej (ADR-085); brak rekordu na dany dzień oznacza, że takich stawek nie ma do wyboru.</summary>
    public static readonly RuleKey<IReadOnlyList<TransakcjaZagraniczna>> TransakcjeZagraniczne = new("vat.transakcje_zagraniczne");

    public static readonly RuleKey<decimal> LimitZwolnieniaPodmiotowego = new("vat.limit_zwolnienia_podmiotowego");
}

internal sealed class FakturaRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(FakturaRuleKeys.Zasady.Name, typeof(ZasadyFakturyVat), "Zasady wyliczeń i terminów faktury VAT (zaokrąglenia, metoda kwoty podatku, próg MPP, terminy wystawienia)", "zasady"),
        new(FakturaRuleKeys.PodstawyZwolnien.Name, typeof(IReadOnlyList<PodstawaZwolnieniaVat>), "Podstawy prawne zwolnienia od VAT do wskazania na fakturze", "słownik"),
        new(FakturaRuleKeys.TransakcjeZagraniczne.Name, typeof(IReadOnlyList<TransakcjaZagraniczna>), "Sprzedaż zagraniczna: WDT, eksport i sprzedaż poza terytorium kraju — warunki, okres ujęcia, pola JPK", "słownik"),
        new(FakturaRuleKeys.LimitZwolnieniaPodmiotowego.Name, typeof(decimal), "Limit wartości sprzedaży dla zwolnienia podmiotowego (art. 113 ust. 1)", "PLN"),
    ];
}

public sealed record StronaFakturyDto(string Nazwa, string? Nip, string KodKraju, string AdresL1, string? AdresL2)
{
    internal static StronaFakturyDto? Z(StronaFaktury? s) => s is null ? null : new(s.Nazwa, s.Nip, s.KodKraju, s.AdresL1, s.AdresL2);

    internal StronaFaktury DoDomeny() => new(Nazwa ?? string.Empty, Nip, KodKraju ?? string.Empty, AdresL1 ?? string.Empty, AdresL2);
}

/// <summary><paramref name="PozycjaKataloguId"/> — pozycja katalogu, z której uzupełniono dane; zapisuje się tylko powiązanie, treść pochodzi z pozostałych pól.</summary>
public sealed record PozycjaFakturyDane(
    string? Nazwa, string? Jednostka, decimal Ilosc, decimal CenaJednostkowa, string? StawkaVat, string? Pkwiu = null, string? StawkaRyczaltu = null,
    string? Cn = null, Guid? PozycjaKataloguId = null);

/// <summary>
/// Dane szkicu faktury (model wejściowy — bez statusu i numeru, ochrona przed mass assignment). Nabywca: <see cref="KontrahentId"/> (migawka danych
/// kontrahenta) albo jawne <see cref="Nabywca"/>; sprzedawca zawsze z profilu firmy.
/// </summary>
public sealed record FakturaDane(
    DateOnly DataWystawienia,
    DateOnly? DataSprzedazy,
    Guid? KontrahentId,
    StronaFakturyDto? Nabywca,
    string? MetodaLiczenia,
    string? MetodaSumowaniaVat,
    IReadOnlyList<PozycjaFakturyDane>? Pozycje,
    bool MechanizmPodzielonejPlatnosci = false,
    string? PodstawaZwolnieniaKod = null,
    string? PodstawaZwolnieniaPrzepis = null,
    DateOnly? TerminPlatnosci = null,
    string? Uwagi = null,
    IReadOnlyDictionary<string, FieldNode>? PolaWlasne = null,
    string? PrzyczynaKorektyKod = null,
    string? PrzyczynaKorektyOpis = null,
    bool AktualizujNabywce = false,
    string? Waluta = null,
    decimal? KursReczny = null,
    string? KursUzasadnienie = null,
    decimal? KwotaZaliczki = null);

public sealed record PozycjaFakturyDto(
    int Lp, string Nazwa, string? Jednostka, decimal Ilosc, decimal CenaJednostkowa, string StawkaVat, decimal Wartosc, decimal? KwotaVat, string? Pkwiu, string? StawkaRyczaltu = null,
    string? Cn = null, Guid? PozycjaKataloguId = null)
{
    internal static PozycjaFakturyDto Z(PozycjaFaktury p) =>
        new(p.Lp, p.Nazwa, p.Jednostka, p.Ilosc, p.CenaJednostkowa, p.StawkaVat, p.Wartosc, p.KwotaVat, p.Pkwiu, p.StawkaRyczaltu, p.Cn, p.PozycjaKataloguId);
}

public sealed record SumaStawkiDto(string StawkaVat, decimal Netto, decimal Vat, decimal Brutto)
{
    internal static SumaStawkiDto Z(SumaStawki s) => new(s.StawkaVat, s.Netto, s.Vat, s.Brutto);
}

public sealed record KursFakturyDto(decimal Kurs, DateOnly? DataTabeli, string? NumerTabeli, string Zrodlo, string? Uzasadnienie);

public sealed record FakturaDto(
    Guid Id, string TypDokumentu, string Status, string? Numer, DateOnly DataWystawienia, DateOnly? DataSprzedazy, StronaFakturyDto? Sprzedawca,
    StronaFakturyDto? Nabywca, Guid? KontrahentId, string MetodaLiczenia, string MetodaSumowaniaVat, string Waluta, bool MechanizmPodzielonejPlatnosci,
    string? PodstawaZwolnieniaKod, string? PodstawaZwolnienia, DateOnly? TerminPlatnosci, string? Uwagi, IReadOnlyList<PozycjaFakturyDto> Pozycje,
    IReadOnlyList<SumaStawkiDto> Podsumowanie, decimal NettoRazem, decimal VatRazem, decimal BruttoRazem, DateTimeOffset UtworzonoO, DateTimeOffset? WystawionoO)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    public bool Szkic => Status == nameof(StatusFaktury.Szkic);

    /// <summary>Ostrzeżenia (kody tłumaczeń) — np. termin wystawienia z art. 106i; nie blokują zapisu.</summary>
    public IReadOnlyList<string> Ostrzezenia { get; init; } = [];

    /// <summary>Wyrazy wymagane na fakturze przez rodzaj transakcji (np. „odwrotne obciążenie” — art. 106e ust. 1 pkt 18).</summary>
    public IReadOnlyList<string> Adnotacje { get; init; } = [];

    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }

    /// <summary>Kurs faktury w walucie obcej (<c>null</c> dla PLN lub gdy nie udało się go jeszcze ustalić).</summary>
    public KursFakturyDto? Kurs { get; init; }

    /// <summary>Sumy w złotych (art. 106e ust. 11, art. 31a) — <c>null</c>, gdy faktura w walucie nie ma kursu.</summary>
    public IReadOnlyList<SumaStawkiDto>? PodsumowaniePln { get; init; }

    public decimal? BruttoRazemPln => PodsumowaniePln?.Sum(s => s.Brutto);

    /// <summary>Dane korekty — tylko dla faktury korygującej (wtedy podsumowanie i sumy są różnicą, a pozycje stanem po korekcie).</summary>
    public KorektaDto? Korekta { get; init; }

    /// <summary>Rodzaj dokumentu: Podstawowa, Zaliczkowa, Koncowa albo Proforma (korekta zachowuje rodzaj faktury korygowanej).</summary>
    public string Rodzaj { get; init; } = nameof(RodzajFaktury.Podstawowa);

    /// <summary>Dane zamówienia — tylko dla faktury zaliczkowej i końcowej (pozycje opisują wtedy zamówienie, a sumy zaliczkę lub resztę).</summary>
    public ZamowienieDto? Zamowienie { get; init; }

    /// <summary>Proforma, z której powstał dokument.</summary>
    public Guid? ProformaId { get; init; }

    /// <summary>Pusty szkic danego rodzaju — wzorzec metadanych formularza nowego dokumentu i edytora układu.</summary>
    internal static FakturaDto Wzorzec(string typ, RodzajFaktury rodzaj) => new(
        Guid.Empty, typ, nameof(StatusFaktury.Szkic), null, default, null, null, null, null, string.Empty, string.Empty, string.Empty,
        false, null, null, null, null, [], [], 0m, 0m, 0m, default, null)
    {
        Rodzaj = rodzaj.ToString(),
    };

    internal static FakturaDto Z(Faktura f) => new(
        f.Id.Value, f.TypDokumentu, f.Status.ToString(), f.Numer, f.DataWystawienia, f.DataSprzedazy, StronaFakturyDto.Z(f.Sprzedawca), StronaFakturyDto.Z(f.Nabywca),
        f.KontrahentId, f.MetodaLiczenia.ToString(), f.MetodaSumowaniaVat.ToString(), f.Waluta, f.MechanizmPodzielonejPlatnosci, f.PodstawaZwolnieniaKod,
        f.PodstawaZwolnienia, f.TerminPlatnosci, f.Uwagi,
        [.. f.Pozycje.Select(PozycjaFakturyDto.Z)], [.. f.Podsumowanie.Select(SumaStawkiDto.Z)], f.NettoRazem, f.VatRazem, f.BruttoRazem, f.UtworzonoO, f.WystawionoO)
    {
        Korekta = KorektaDto.Z(f),
        Rodzaj = f.Rodzaj.ToString(),
        Zamowienie = ZamowienieDto.Z(f),
        ProformaId = f.ProformaId,
        Kurs = f.Kurs is { } k ? new(k.Kurs, k.DataTabeli, k.NumerTabeli, k.Zrodlo, k.Uzasadnienie) : null,
        PodsumowaniePln = f.PodsumowaniePln?.Select(SumaStawkiDto.Z).ToList(),
    };
}

public sealed record KryteriaFaktur(
    string? Fraza, StatusFaktury? Status, string? TypDokumentu, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string Sortowanie, bool Malejaco, int Pominiecie, int Limit,
    CustomFieldQuery? PolaWlasne = null);

public interface IFakturaRepository
{
    void Add(Faktura faktura);

    void Remove(Faktura faktura);

    Task<Faktura?> GetAsync(FakturaId id, CancellationToken cancellationToken);

    /// <summary>Korekty faktury pierwotnej w kolejności numerów (szkic, jeśli jest, zawsze ostatni).</summary>
    Task<IReadOnlyList<Faktura>> KorektyAsync(Guid korygowanaFakturaId, CancellationToken cancellationToken);

    /// <summary>Dokumenty zamówienia (zaliczki, potem faktura końcowa) w kolejności numerów; szkic, jeśli jest, zawsze ostatni.</summary>
    Task<IReadOnlyList<Faktura>> ZamowienieAsync(Guid zamowienieId, CancellationToken cancellationToken);

    /// <summary>Dokument utworzony na podstawie proformy.</summary>
    Task<Faktura?> ZProformyAsync(Guid proformaId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Faktura>> SearchAsync(KryteriaFaktur kryteria, CancellationToken cancellationToken);
}

public static class FakturySupport
{
    public const string TypZasobu = "faktura";
    public static readonly Error NieIstnieje = Error.NotFound("faktura.nie_istnieje", "Faktura nie istnieje.");

    internal static readonly Error NieznanyTyp = Error.Validation(
        "faktura.typ", "Nieznany typ dokumentu faktury.", new Dictionary<string, string[]> { ["typ"] = ["Typ spoza rejestru typów dokumentów."] });

    /// <summary>Typ, który można utworzyć od zera: korekta i faktura końcowa powstają wyłącznie z istniejących dokumentów.</summary>
    internal static (IDocumentTypeDefinition Typ, RodzajFaktury Rodzaj)? NowyTyp(RejestrTypowDokumentow typy, string? kod) =>
        typy.Znajdz(string.IsNullOrWhiteSpace(kod) ? FakturaVatTypDokumentu.KodTypu : kod) is { } typ
        && AgregatyDokumentow.RodzajFaktury(typ.Agregat) is { } rodzaj and not RodzajFaktury.Koncowa
            ? (typ, rodzaj)
            : null;

    internal static async Task<Result<(ZasadyFakturyVat Zasady, IReadOnlyList<string> Stawki, IReadOnlyList<PodstawaZwolnieniaVat> Podstawy)>> RegulyAsync(
        IRuleSetResolver reguly, DateOnly dzien, CancellationToken cancellationToken)
    {
        var zestaw = await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        var zasady = zestaw.Get(FakturaRuleKeys.Zasady);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        var stawki = zestaw.Get(RuleKeys.VatStawki);
        if (stawki.IsFailure)
        {
            return stawki.Error;
        }

        var podstawy = zestaw.Get(FakturaRuleKeys.PodstawyZwolnien);
        if (podstawy.IsFailure)
        {
            return podstawy.Error;
        }

        var transakcje = Transakcje(zestaw);
        return (zasady.Value with { TransakcjeZagraniczne = transakcje }, [.. stawki.Value, .. transakcje.Select(t => t.Kod)], podstawy.Value);
    }

    internal static IReadOnlyList<TransakcjaZagraniczna> Transakcje(IRuleSet zestaw) =>
        zestaw.Get(FakturaRuleKeys.TransakcjeZagraniczne) is { IsSuccess: true } t ? t.Value : [];

    /// <summary>Uzupełnia odczyt o to, co wynika z reguł na dzień faktury: ostrzeżenia i obowiązkowe adnotacje.</summary>
    internal static FakturaDto ZRegul(FakturaDto f, ZasadyFakturyVat zasady) => f with
    {
        Ostrzezenia = Ostrzezenia(f, zasady),
        Adnotacje = [.. TransakcjeFaktury(f, zasady).Select(t => t.Adnotacja).OfType<string>().Distinct(StringComparer.Ordinal)],
    };

    private static IEnumerable<TransakcjaZagraniczna> TransakcjeFaktury(FakturaDto f, ZasadyFakturyVat zasady) =>
        f.Pozycje.Select(p => p.StawkaVat).Distinct(StringComparer.Ordinal).Select(zasady.Transakcja).OfType<TransakcjaZagraniczna>();

    /// <summary>Dzień reguł: data sprzedaży (obowiązek podatkowy), a gdy brak — data wystawienia.</summary>
    internal static DateOnly DzienRegul(DateOnly dataWystawienia, DateOnly? dataSprzedazy) => dataSprzedazy ?? dataWystawienia;

    internal static string Adres1(string? ulica, string? nrBudynku, string? nrLokalu, string? miejscowosc)
    {
        var nr = string.IsNullOrWhiteSpace(nrLokalu) ? nrBudynku : $"{nrBudynku}/{nrLokalu}";
        var baza = string.IsNullOrWhiteSpace(ulica) ? miejscowosc : ulica;
        return string.Join(' ', new[] { baza, nr }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
    }

    internal static string? Adres2(string? kodPocztowy, string? miejscowosc) =>
        string.Join(' ', new[] { kodPocztowy, miejscowosc }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim() is { Length: > 0 } s ? s : null;

    internal static StronaFaktury? Sprzedawca(FirmaProfilDto? firma)
    {
        var adres = firma?.AdresDzialalnosci ?? firma?.AdresSiedziby;
        return firma is null || adres is null
            ? null
            : new StronaFaktury(firma.NazwaPelna, firma.Nip, adres.Kraj, Adres1(adres.Ulica, adres.NrBudynku, adres.NrLokalu, adres.Miejscowosc), Adres2(adres.KodPocztowy, adres.Miejscowosc));
    }

    internal static StronaFaktury? Nabywca(KontrahentDto k) => k.Adres is not { } a
        ? null
        : new StronaFaktury(
            k.Nazwa, k.RodzajIdentyfikatora is nameof(RodzajIdentyfikatora.Nip) or nameof(RodzajIdentyfikatora.NumerVatUe) ? k.Identyfikator : null, a.Kraj, Adres1(a.Ulica, a.NrBudynku, a.NrLokalu, a.Miejscowosc), Adres2(a.KodPocztowy, a.Miejscowosc));

    /// <summary>Ostrzeżenia terminowe (art. 106i ust. 1 i 7, wartości z reguł) — informacja, nie blokada (wyjątki z art. 106i ust. 3–9 nie są modelowane).</summary>
    internal static IReadOnlyList<string> Ostrzezenia(FakturaDto f, ZasadyFakturyVat zasady)
    {
        if (f.Korekta is not null || f.Rodzaj == nameof(RodzajFaktury.Proforma))
        {
            // Terminy z art. 106i i próg MPP dotyczą faktury pierwotnej, nie korekty; proforma nie jest fakturą.
            return [];
        }

        var wynik = new List<string>();
        if (f.DataSprzedazy is { } sprzedaz)
        {
            var koniec = new DateOnly(sprzedaz.Year, sprzedaz.Month, 1).AddMonths(1).AddDays(zasady.DzienMiesiacaNastepnegoTerminuWystawienia - 1);
            if (f.DataWystawienia > koniec)
            {
                wynik.Add("faktura.ostrzezenie.termin_wystawienia");
            }

            if (f.DataWystawienia < sprzedaz.AddDays(-zasady.MaksDniWystawieniaPrzedSprzedaza))
            {
                wynik.Add("faktura.ostrzezenie.za_wczesnie");
            }
        }

        if (f.PodsumowaniePln is null)
        {
            wynik.Add("faktura.ostrzezenie.brak_kursu");
        }

        var transakcje = TransakcjeFaktury(f, zasady).ToList();
        if (transakcje.Any(t => t.WymagaNumeruVatUe))
        {
            wynik.Add("faktura.ostrzezenie.vat_ue");
        }

        if (transakcje.Any(t => t.Dowody is not null))
        {
            wynik.Add("faktura.ostrzezenie.dowody");
        }

        if (transakcje.Count == 0 && (f.BruttoRazemPln ?? f.BruttoRazem) > zasady.ProgMppNaleznoscOgolem && !f.MechanizmPodzielonejPlatnosci && f.Nabywca?.Nip is not null)
        {
            wynik.Add("faktura.ostrzezenie.mpp_do_sprawdzenia");
        }

        if (f is { Rodzaj: nameof(RodzajFaktury.Zaliczkowa), Zamowienie: { WartoscBrutto: > 0m, PozostaloBrutto: <= 0m } })
        {
            wynik.Add("faktura.ostrzezenie.zaliczka_calosc");
        }

        return wynik;
    }
}

/// <summary>Buduje dane domenowe z modelu wejściowego: sprzedawca z profilu firmy, nabywca z kontrahenta (migawka), stawki i podstawa zwolnienia z reguł.</summary>
internal sealed class FakturaBudowniczy(IFirmaRepository firmy, IKontrahenciQueries kontrahenci, IRuleSetResolver reguly, KursFakturyService kursy,
    ZaliczkiZamowieniaService zaliczki, StawkiRyczaltu stawkiRyczaltu, IKatalogNaFakturze katalog)
{
    public async Task<Result<(DaneFaktury Dane, ZasadyFakturyVat Zasady)>> ZbudujAsync(FakturaDane d, CancellationToken ct, Faktura? korekta = null)
    {
        var dzien = FakturySupport.DzienRegul(d.DataWystawienia, d.DataSprzedazy);
        var r = await FakturySupport.RegulyAsync(reguly, dzien, ct).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var (zasady, stawki, podstawy) = r.Value;
        var bledy = new Dictionary<string, string[]>();
        var pozycje = d.Pozycje ?? [];
        for (var i = 0; i < pozycje.Count; i++)
        {
            var s = Faktura.NormalizujStawke(pozycje[i].StawkaVat);
            if (s is not null && !stawki.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)))
            {
                bledy[$"pozycje[{i}].stawkaVat"] = [$"Dozwolone klucze: {string.Join(", ", stawki)}."];
            }
        }

        if (pozycje.Any(p => !string.IsNullOrWhiteSpace(p.StawkaRyczaltu)))
        {
            var ryczalt = await stawkiRyczaltu.StawkiAsync(dzien, ct).ConfigureAwait(false);
            for (var i = 0; i < pozycje.Count; i++)
            {
                if (pozycje[i].StawkaRyczaltu?.Trim() is { Length: > 0 } kod && ryczalt.All(s => s.Kod != kod))
                {
                    bledy[$"pozycje[{i}].stawkaRyczaltu"] = ["Nieznana stawka ryczałtu w tym roku."];
                }
            }
        }

        await PowiazaniaZKatalogiem.SprawdzAsync(katalog, pozycje, korekta, bledy, ct).ConfigureAwait(false);

        string? podstawaKod = null;
        string? podstawa = null;
        if (!string.IsNullOrWhiteSpace(d.PodstawaZwolnieniaKod))
        {
            var def = podstawy.FirstOrDefault(p => string.Equals(p.Kod, d.PodstawaZwolnieniaKod.Trim(), StringComparison.OrdinalIgnoreCase));
            if (def is null)
            {
                bledy["podstawaZwolnieniaKod"] = [$"Dozwolone podstawy: {string.Join(", ", podstawy.Select(p => p.Kod))}."];
            }
            else if (def.WymagaUzupelnienia && string.IsNullOrWhiteSpace(d.PodstawaZwolnieniaPrzepis))
            {
                bledy["podstawaZwolnieniaPrzepis"] = ["Wskaż konkretny przepis (np. punkt art. 43 ust. 1)."];
            }
            else
            {
                podstawaKod = def.Kod;
                podstawa = def.WymagaUzupelnienia ? d.PodstawaZwolnieniaPrzepis!.Trim() : def.Przepis;
            }
        }

        PrzyczynaKorekty? przyczyna = null;
        if (!string.IsNullOrWhiteSpace(d.PrzyczynaKorektyKod))
        {
            var slownik = (await reguly.ForAsync(d.DataWystawienia, ct).ConfigureAwait(false)).Get(KorektaRuleKeys.Przyczyny);
            if (slownik.IsFailure)
            {
                return slownik.Error;
            }

            if (slownik.Value.FirstOrDefault(p => string.Equals(p.Kod, d.PrzyczynaKorektyKod.Trim(), StringComparison.OrdinalIgnoreCase)) is { } def)
            {
                przyczyna = new PrzyczynaKorekty(def.Kod, def.Charakter, d.PrzyczynaKorektyOpis);
            }
            else
            {
                bledy["przyczynaKorektyKod"] = [$"Dozwolone przyczyny: {string.Join(", ", slownik.Value.Select(p => p.Kod))}."];
            }
        }

        StronaFaktury? nabywca = d.Nabywca?.DoDomeny();
        if (korekta?.Korekta is not null && d.Nabywca is null && d.KontrahentId == korekta.KontrahentId && !d.AktualizujNabywce)
        {
            // Korekta przepisuje nabywcę z dokumentu korygowanego (art. 106j ust. 2 pkt 3 lit. a); nowe dane tylko na wyraźne żądanie.
            nabywca = korekta.Nabywca;
        }
        else if (d.KontrahentId is { } kid)
        {
            if (await kontrahenci.MigawkaAsync(kid, ct).ConfigureAwait(false) is not { } k)
            {
                bledy["kontrahentId"] = ["Kontrahent nie istnieje."];
            }
            else if (FakturySupport.Nabywca(k) is not { } migawka)
            {
                bledy["kontrahentId"] = ["Kontrahent nie ma adresu — uzupełnij dane kontrahenta."];
            }
            else
            {
                nabywca = migawka;
            }
        }

        if (!Enum.TryParse<MetodaLiczeniaFaktury>(d.MetodaLiczenia ?? nameof(MetodaLiczeniaFaktury.OdNetto), true, out var metoda) || !Enum.IsDefined(metoda))
        {
            bledy["metodaLiczenia"] = ["Metoda liczenia: OdNetto lub OdBrutto."];
        }

        if (!Enum.TryParse<MetodaSumowaniaVat>(d.MetodaSumowaniaVat ?? zasady.MetodaVatDomyslna, true, out var sumowanie) || !Enum.IsDefined(sumowanie))
        {
            bledy["metodaSumowaniaVat"] = [$"Dozwolone metody: {string.Join(", ", zasady.MetodyVatDozwolone)}."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("faktura.niepoprawna", "Dane faktury są niepoprawne.", bledy);
        }

        var waluta = string.IsNullOrWhiteSpace(d.Waluta) ? korekta?.Korekta is not null ? korekta.Waluta : Faktura.WalutaKrajowa : d.Waluta.Trim().ToUpperInvariant();
        KursFaktury? kurs = null;
        if (korekta?.Korekta is not null)
        {
            kurs = korekta.Kurs;
        }
        else if (d.KursReczny is { } reczny)
        {
            kurs = new KursFaktury(reczny, null, null, KursFaktury.ZrodloReczne, d.KursUzasadnienie?.Trim());
        }
        else if (waluta != Faktura.WalutaKrajowa)
        {
            // Szkic można zapisać bez kursu (NBP niedostępny, data przyszła) — kurs jest wymagany dopiero przy wystawieniu.
            var ustalony = await kursy.UstalAsync(waluta, d.DataWystawienia, d.DataSprzedazy, ct).ConfigureAwait(false);
            if (ustalony.IsFailure && ustalony.Error.Type == ErrorType.Validation)
            {
                return Error.Validation("faktura.niepoprawna", "Dane faktury są niepoprawne.", new Dictionary<string, string[]> { ["waluta"] = ["Kod waluty to 3 litery (ISO 4217)."] });
            }

            kurs = ustalony.IsSuccess ? ustalony.Value : null;
        }

        StronaFaktury? sprzedawca;
        if (korekta?.Korekta is not null)
        {
            sprzedawca = korekta.Sprzedawca;
        }
        else
        {
            var firma = await firmy.GetAsync(ct).ConfigureAwait(false);
            sprzedawca = firma is null ? null : FakturySupport.Sprzedawca(FirmaProfilDto.Z(firma));
        }

        IReadOnlyList<ZaliczkaFaktury>? wczesniejsze = korekta is { Korekta: null, ZamowienieId: { } zamowienie, NrWZamowieniu: { } nr }
            ? await zaliczki.StanAsync(zamowienie, nr, ct).ConfigureAwait(false)
            : null;
        var dane = new DaneFaktury(
            d.DataWystawienia, d.DataSprzedazy, sprzedawca, nabywca, d.KontrahentId, metoda, sumowanie,
            [.. pozycje.Select(p => new DanePozycjiFaktury(p.Nazwa, p.Jednostka, p.Ilosc, p.CenaJednostkowa, p.StawkaVat, p.Pkwiu, p.StawkaRyczaltu, p.Cn, p.PozycjaKataloguId))],
            d.MechanizmPodzielonejPlatnosci, podstawaKod, podstawa, d.TerminPlatnosci, d.Uwagi, przyczyna, waluta, kurs, d.KwotaZaliczki, wczesniejsze);
        return (dane, zasady);
    }
}

// ---------- Zapytania ----------

[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record SzukajFaktur(
    string? Fraza, string? Status, string? Typ, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string? Sort, int? Limit, string? Kursor,
    IReadOnlyDictionary<string, string>? PolaWlasne = null)
    : IQuery<CursorPage<FakturaDto>>, ITenantScoped;

public sealed class SzukajFakturValidator : AbstractValidator<SzukajFaktur>
{
    public SzukajFakturValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusFaktury>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Status)).WithMessage("Status: Szkic lub Wystawiona.");
        RuleFor(x => x.Typ).MaximumLength(16);
        RuleFor(x => x).Must(x => x.Od is null || x.Do is null || x.Od <= x.Do).WithName("dataOd").WithMessage("Data od nie może być późniejsza niż data do.");
    }
}

internal sealed class SzukajFakturHandler(IFakturaRepository faktury, ICursorCodec cursors, ICustomFieldsService poleWlasne)
    : IRequestHandler<SzukajFaktur, Result<CursorPage<FakturaDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["dataWystawienia", "numer", "brutto", "utworzono"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<FakturaDto>>> Handle(SzukajFaktur request, CancellationToken cancellationToken)
    {
        var sort = SortSpec.Parse(request.Sort, Dozwolone, new SortField("dataWystawienia", true));
        if (sort.IsFailure)
        {
            return sort.Error;
        }

        var pole = sort.Value.Fields[0];
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != $"{pole.Name}:{pole.Descending}" || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        var filtry = await poleWlasne.ParseFiltersAsync(FakturaPolaWlasne.EntityType, request.PolaWlasne, cancellationToken).ConfigureAwait(false);
        if (filtry.IsFailure)
        {
            return filtry.Error;
        }

        StatusFaktury? status = Enum.TryParse<StatusFaktury>(request.Status, true, out var s) ? s : null;
        var kryteria = new KryteriaFaktur(
            request.Fraza?.Trim(), status, request.Typ?.Trim().ToUpperInvariant(), request.Od, request.Do, request.KontrahentId, pole.Name, pole.Descending, przesuniecie,
            page.Limit, filtry.Value);
        var wiersze = await faktury.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        string? next = wiersze.Count > page.Limit ? cursors.Encode($"{pole.Name}:{pole.Descending}|{przesuniecie + page.Limit}") : null;
        var dtos = new List<FakturaDto>();
        foreach (var f in wiersze.Take(page.Limit))
        {
            dtos.Add(FakturaDto.Z(f) with { PolaWlasne = await poleWlasne.ReadAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, false, cancellationToken).ConfigureAwait(false) });
        }

        return new CursorPage<FakturaDto>(dtos, next);
    }
}

[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record PobierzFakture(Guid Id) : IQuery<FakturaDto>, ITenantScoped;

internal sealed class PobierzFaktureHandler(IFakturaRepository faktury, ICustomFieldsService poleWlasne, IRuleSetResolver reguly)
    : IRequestHandler<PobierzFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(PobierzFakture request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        return await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

internal static class FakturaOdczyt
{
    public static async Task<FakturaDto> DtoAsync(Faktura f, ICustomFieldsService poleWlasne, IRuleSetResolver reguly, CancellationToken ct)
    {
        var dto = FakturaDto.Z(f) with { PolaWlasne = await poleWlasne.ReadAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, true, ct).ConfigureAwait(false) };
        var r = await FakturySupport.RegulyAsync(reguly, FakturySupport.DzienRegul(f.DataWystawienia, f.DataSprzedazy), ct).ConfigureAwait(false);
        return r.IsSuccess ? FakturySupport.ZRegul(dto, r.Value.Zasady) : dto;
    }
}

/// <summary>Historia zmian faktury = wpisy dziennika audytu zasobu.</summary>
[RequiresPermission("faktury.odczyt")]
public sealed record HistoriaFaktury(Guid Id, int? Limit) : IQuery<IReadOnlyList<AuditEntryDto>>, ITenantScoped;

internal sealed class HistoriaFakturyHandler(IFakturaRepository faktury, IAuditLog audit) : IRequestHandler<HistoriaFaktury, Result<IReadOnlyList<AuditEntryDto>>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(HistoriaFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is null)
        {
            return FakturySupport.NieIstnieje;
        }

        var wpisy = await audit.QueryAsync(
            new AuditQuery(null, null, null, null, FakturySupport.TypZasobu, request.Id.ToString(), null, Math.Clamp(request.Limit ?? 50, 1, 200)), cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<AuditEntryDto>>.Success(wpisy);
    }
}

/// <summary>Podgląd wyliczeń bez zapisu (formularz SPA przelicza sumy na serwerze — jedno źródło prawdy dla zaokrągleń).</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record PrzeliczFakture(FakturaDane Dane, Guid? Id = null, string? Typ = null) : IQuery<FakturaDto>, ITenantScoped;

public sealed class PrzeliczFaktureValidator : AbstractValidator<PrzeliczFakture>
{
    public PrzeliczFaktureValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new FakturaDaneValidator());
        RuleFor(x => x.Typ).MaximumLength(16);
    }
}

internal sealed class PrzeliczFaktureHandler(IFakturaRepository faktury, FakturaBudowniczy budowniczy, ITenantContext tenant, TimeProvider time, IIdGenerator ids, RejestrTypowDokumentow typy)
    : IRequestHandler<PrzeliczFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(PrzeliczFakture request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        // Istniejący dokument: podgląd zachowuje jego rodzaj (korekta liczy różnice od stanu przed).
        Faktura? istniejaca = null;
        if (request.Id is { } id)
        {
            istniejaca = await faktury.GetAsync(new FakturaId(id), cancellationToken).ConfigureAwait(false);
            if (istniejaca is null)
            {
                return FakturySupport.NieIstnieje;
            }
        }

        if (FakturySupport.NowyTyp(typy, request.Typ) is not { } nowy)
        {
            return FakturySupport.NieznanyTyp;
        }

        var zbudowane = await budowniczy.ZbudujAsync(request.Dane, cancellationToken, istniejaca).ConfigureAwait(false);
        if (zbudowane.IsFailure)
        {
            return zbudowane.Error;
        }

        var f = istniejaca is not null
            ? istniejaca.Podglad(zbudowane.Value.Dane, zbudowane.Value.Zasady)
            : Faktura.UtworzSzkic(new FakturaId(ids.NewId()), tenantId, nowy.Typ.Kod, zbudowane.Value.Dane, zbudowane.Value.Zasady, time.GetUtcNow(), nowy.Rodzaj);
        if (f.IsFailure)
        {
            return f.Error;
        }

        return FakturySupport.ZRegul(FakturaDto.Z(f.Value), zbudowane.Value.Zasady);
    }
}

// ---------- Komendy ----------

public sealed class FakturaDaneValidator : AbstractValidator<FakturaDane>
{
    public FakturaDaneValidator()
    {
        RuleFor(x => x.Pozycje).Must(p => p is null || p.Count <= Faktura.MaksymalnaLiczbaPozycji);
        RuleForEach(x => x.Pozycje).ChildRules(p =>
        {
            p.RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscPozycji);
            p.RuleFor(x => x.Jednostka).MaximumLength(Faktura.MaksymalnaDlugoscJednostki);
            p.RuleFor(x => x.Ilosc).GreaterThanOrEqualTo(0).LessThanOrEqualTo(Faktura.MaksymalnaKwota);
            p.RuleFor(x => x.CenaJednostkowa).GreaterThanOrEqualTo(0).LessThanOrEqualTo(Faktura.MaksymalnaKwota);
            p.RuleFor(x => x.StawkaVat).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscStawki);
            p.RuleFor(x => x.Pkwiu).MaximumLength(16);
            p.RuleFor(x => x.Cn).MaximumLength(Faktura.MaksymalnaDlugoscCn);
        });
        RuleFor(x => x.MetodaLiczenia).MaximumLength(16);
        RuleFor(x => x.MetodaSumowaniaVat).MaximumLength(16);
        RuleFor(x => x.PodstawaZwolnieniaKod).MaximumLength(32);
        RuleFor(x => x.PodstawaZwolnieniaPrzepis).MaximumLength(Faktura.MaksymalnaDlugoscPodstawy);
        RuleFor(x => x.Uwagi).MaximumLength(Faktura.MaksymalnaDlugoscUwag);
        RuleFor(x => x.PrzyczynaKorektyKod).MaximumLength(32);
        RuleFor(x => x.Waluta).MaximumLength(3);
        RuleFor(x => x.KursReczny).GreaterThan(0).LessThanOrEqualTo(KursFaktury.MaksymalnyKurs).When(x => x.KursReczny is not null);
        RuleFor(x => x.KwotaZaliczki).GreaterThanOrEqualTo(0).LessThanOrEqualTo(Faktura.MaksymalnaKwota).When(x => x.KwotaZaliczki is not null);
        RuleFor(x => x.KursUzasadnienie).MaximumLength(KursFaktury.MaksymalnaDlugoscUzasadnienia);
        RuleFor(x => x.PrzyczynaKorektyOpis).MaximumLength(Faktura.MaksymalnaDlugoscPrzyczyny);
        RuleFor(x => x.Nabywca!.Nazwa).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscNazwy).When(x => x.Nabywca is not null);
        RuleFor(x => x.Nabywca!.KodKraju).NotEmpty().Length(2).When(x => x.Nabywca is not null);
        RuleFor(x => x.Nabywca!.AdresL1).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscAdresu).When(x => x.Nabywca is not null);
        RuleFor(x => x.Nabywca!.Nip).MaximumLength(32).When(x => x.Nabywca is not null);
    }
}

[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record UtworzFakture(FakturaDane Dane, string? Typ = null) : ICommand<FakturaDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzFaktureValidator : AbstractValidator<UtworzFakture>
{
    public UtworzFaktureValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new FakturaDaneValidator());
        RuleFor(x => x.Typ).MaximumLength(16);
    }
}

internal sealed class UtworzFaktureHandler(
    IFakturaRepository faktury, ITenantContext tenant, IIdGenerator ids, TimeProvider time, ICustomFieldsService poleWlasne, FakturaBudowniczy budowniczy,
    RejestrTypowDokumentow typy, IRuleSetResolver reguly)
    : IRequestHandler<UtworzFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(UtworzFakture request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (FakturySupport.NowyTyp(typy, request.Typ) is not { } nowy)
        {
            return FakturySupport.NieznanyTyp;
        }

        var zbudowane = await budowniczy.ZbudujAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (zbudowane.IsFailure)
        {
            return zbudowane.Error;
        }

        var nowa = Faktura.UtworzSzkic(new FakturaId(ids.NewId()), tenantId, nowy.Typ.Kod, zbudowane.Value.Dane, zbudowane.Value.Zasady, time.GetUtcNow(), nowy.Rodzaj);
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        var f = nowa.Value;
        faktury.Add(f);
        var pola = await poleWlasne.ApplyAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, request.Dane.PolaWlasne, true, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record ZmienFakture(Guid Id, FakturaDane Dane) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienFaktureValidator : AbstractValidator<ZmienFakture>
{
    public ZmienFaktureValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new FakturaDaneValidator());
}

internal sealed class ZmienFaktureHandler(IFakturaRepository faktury, ICustomFieldsService poleWlasne, FakturaBudowniczy budowniczy, IRuleSetResolver reguly)
    : IRequestHandler<ZmienFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(ZmienFakture request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (f.Status != StatusFaktury.Szkic)
        {
            return Error.BusinessRule("faktura.wystawiona", "Faktura jest wystawiona — zmiana treści jest możliwa wyłącznie fakturą korygującą.");
        }

        var zbudowane = await budowniczy.ZbudujAsync(request.Dane, cancellationToken, f).ConfigureAwait(false);
        if (zbudowane.IsFailure)
        {
            return zbudowane.Error;
        }

        var wynik = f.Zmien(zbudowane.Value.Dane, zbudowane.Value.Zasady);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var pola = await poleWlasne.ApplyAsync(FakturaPolaWlasne.EntityType, f, f.Id.Value, request.Dane.PolaWlasne, false, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Wystawienie: kontrola kompletności, nadanie numeru z serii typu (licznik z blokadą w transakcji komendy — rollback nie zostawia luki), zamrożenie treści.
/// Idempotentne przez <c>Idempotency-Key</c>; ponowne wystawienie bez klucza → 422 <c>faktura.wystawiona</c>.
/// </summary>
[RequiresPermission("faktury.wystaw")]
[AllowApiKey]
public sealed record WystawFakture(Guid Id) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WystawFaktureHandler(
    IFakturaRepository faktury, INumeracjaService numeracja, IRuleSetResolver reguly, TimeProvider time, ICustomFieldsService poleWlasne,
    KursFakturyService kursy, ZaliczkiZamowieniaService zaliczki)
    : IRequestHandler<WystawFakture, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(WystawFakture request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var r = await FakturySupport.RegulyAsync(reguly, FakturySupport.DzienRegul(f.DataWystawienia, f.DataSprzedazy), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        if (f.Status == StatusFaktury.Szkic && f.Waluta != Faktura.WalutaKrajowa && f.Rodzaj != RodzajFaktury.Proforma && f.Korekta is null && f.Kurs is not { CzyReczny: true })
        {
            // Kurs ustalany na nowo: szkic mógł powstać, zanim NBP ogłosił właściwą tabelę.
            var kurs = await kursy.UstalAsync(f.Waluta, f.DataWystawienia, f.DataSprzedazy, cancellationToken).ConfigureAwait(false);
            if (kurs.IsFailure)
            {
                return kurs.Error;
            }

            f.UstalKurs(kurs.Value);
        }

        if (f is { Status: StatusFaktury.Szkic, Korekta: null, Zamowienie: { } z, ZamowienieId: { } zamowienie, NrWZamowieniu: { } nr }
            && !z.TeSameZaliczki(await zaliczki.StanAsync(zamowienie, nr, cancellationToken).ConfigureAwait(false)))
        {
            return Error.Conflict("faktura.zaliczki_zmienione", "Faktury zaliczkowe zostały skorygowane — zapisz szkic ponownie, żeby przeliczyć kwoty.");
        }

        // Najpierw kompletność, potem numer: błąd walidacji nie zużywa numeru (a i tak rollback transakcji cofa licznik).
        var gotowosc = f.SprawdzGotowoscDoWystawienia(r.Value.Zasady);
        if (gotowosc.IsFailure)
        {
            return gotowosc.Error;
        }

        var numer = await numeracja.NadajNumerAsync(f.TypDokumentu, f.DataWystawienia, cancellationToken).ConfigureAwait(false);
        if (numer.IsFailure)
        {
            return numer.Error;
        }

        var wynik = f.Wystaw(numer.Value, r.Value.Zasady, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await FakturaOdczyt.DtoAsync(f, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record UsunSzkicFaktury(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunSzkicFakturyHandler(IFakturaRepository faktury) : IRequestHandler<UsunSzkicFaktury, Result>
{
    public async Task<Result> Handle(UsunSzkicFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var wynik = f.OznaczUsuniecieSzkicu();
        if (wynik.IsSuccess)
        {
            faktury.Remove(f);
        }

        return wynik;
    }
}

// ---------- Akcje, uprawnienia, nawigacja ----------

internal sealed class FakturaActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var baza = $"/api/v1/faktury/{f.Id}";
        const string Wystawiona = "Faktura jest wystawiona — zmiana tylko korektą.";
        yield return new ActionDefinition(new ResourceAction("edytuj", "Edytuj", "PUT", baza), "faktury.edycja", f.Szkic ? null : Wystawiona);
        yield return new ActionDefinition(new ResourceAction("wystaw", "Wystaw", "POST", $"{baza}/wystaw"), "faktury.wystaw", f.Szkic ? null : "Faktura jest już wystawiona.");
        yield return new ActionDefinition(new ResourceAction("usun", "Usuń szkic", "DELETE", baza), "faktury.edycja", f.Szkic ? null : Wystawiona);
    }
}

internal sealed class FakturaActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        FakturySupport.TypZasobu, "Faktura", typeof(FakturaDto), r => ((FakturaDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "faktury.edycja"),
            new ActionDescriptor("wystaw", "Wystaw", "faktury.wystaw"),
            new ActionDescriptor("usun", "Usuń szkic", "faktury.edycja"),
            new ActionDescriptor("koryguj", "Wystaw korektę", "faktury.korekty"),
        ]);
}

internal sealed class FakturyPermissionProvider : IPermissionProvider
{
    public string Modul => "Faktury";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("faktury", "odczyt", "Podgląd faktur i typów dokumentów"),
        new("faktury", "edycja", "Tworzenie i edycja szkiców faktur, usuwanie szkiców"),
        new("faktury", "wystaw", "Wystawianie faktur (nadanie numeru, zamrożenie treści)"),
    ];
}

internal sealed class FakturyNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("faktury", "Faktury sprzedaży", "/faktury", "receipt_long", "faktury.odczyt", 5, "Dokumenty"),
    ];
}
