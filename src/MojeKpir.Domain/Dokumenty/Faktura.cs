using System.Globalization;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Dokumenty;

public readonly record struct FakturaId(Guid Value) : IStronglyTypedId;

[EventContract("faktura.created", 1)]
public sealed record FakturaUtworzona(Guid TenantId, Guid FakturaId, string TypDokumentu) : IDomainEvent;

[EventContract("faktura.changed", 1)]
public sealed record FakturaZmieniona(Guid TenantId, Guid FakturaId) : IDomainEvent;

[EventContract("faktura.issued", 1)]
public sealed record FakturaWystawiona(
    Guid TenantId, Guid FakturaId, string TypDokumentu, string Numer, DateOnly DataWystawienia, DateOnly? DataSprzedazy, Guid? KontrahentId,
    string Waluta, decimal NettoRazem, decimal VatRazem, decimal BruttoRazem) : IDomainEvent;

[EventContract("faktura.draft_deleted", 1)]
public sealed record SzkicFakturyUsuniety(Guid TenantId, Guid FakturaId) : IDomainEvent;

public enum StatusFaktury
{
    Szkic = 1,
    Wystawiona = 2,
}

/// <summary>Czy ceny jednostkowe pozycji są netto (art. 106e ust. 1 pkt 9 i 11) czy brutto (art. 106e ust. 7–9).</summary>
public enum MetodaLiczeniaFaktury
{
    OdNetto = 1,
    OdBrutto = 2,
}

/// <summary>
/// Sposób ustalenia kwoty podatku per stawka: od sumy wartości per stawka (art. 106e ust. 1 pkt 14, ust. 7) albo jako suma kwot podatku
/// pozycji (art. 106e ust. 10). Dozwolone metody i domyślna pochodzą z reguły <c>vat.zasady_faktury</c>.
/// </summary>
public enum MetodaSumowaniaVat
{
    OdSumyStawki = 1,
    SumaPozycji = 2,
}

/// <summary>Zasady wyliczeń faktury VAT z danych reguł (<c>vat.zasady_faktury</c>, ADR-073) — żadna z tych wartości nie jest zaszyta w kodzie.</summary>
public sealed record ZasadyFakturyVat(
    int MiejscaZaokraglenia,
    string MetodaVatDomyslna,
    IReadOnlyList<string> MetodyVatDozwolone,
    IReadOnlyList<string> StawkiZwolnione,
    decimal ProgMppNaleznoscOgolem,
    int DzienMiesiacaNastepnegoTerminuWystawienia,
    int MaksDniWystawieniaPrzedSprzedaza)
{
    public decimal Zaokraglij(decimal kwota) => decimal.Round(kwota, MiejscaZaokraglenia, MidpointRounding.AwayFromZero);

    public bool CzyZwolniona(string stawka) => StawkiZwolnione.Any(s => string.Equals(s, stawka, StringComparison.OrdinalIgnoreCase));

    public bool CzyMetodaDozwolona(MetodaSumowaniaVat metoda) => MetodyVatDozwolone.Contains(metoda.ToString(), StringComparer.Ordinal);
}

/// <summary>Podstawa prawna zwolnienia do oznaczenia na fakturze (art. 106e ust. 1 pkt 19) — słownik z reguły <c>vat.podstawy_zwolnien</c>.</summary>
public sealed record PodstawaZwolnieniaVat(string Kod, string Przepis, bool WymagaUzupelnienia, string Jednostka);

/// <summary>Migawka strony faktury (art. 106e ust. 1 pkt 3–5) — adres w układzie FA(3): kod kraju, linia 1, linia 2.</summary>
public sealed record StronaFaktury(string Nazwa, string? Nip, string KodKraju, string AdresL1, string? AdresL2);

/// <summary>Pozycja faktury (art. 106e ust. 1 pkt 7–12). <see cref="Wartosc"/> to wartość netto (metoda od netto) albo brutto (metoda od brutto).</summary>
public sealed record PozycjaFaktury(
    int Lp, string Nazwa, string? Jednostka, decimal Ilosc, decimal CenaJednostkowa, string StawkaVat, decimal Wartosc, decimal? KwotaVat, string? Pkwiu);

/// <summary>Podsumowanie per stawka (art. 106e ust. 1 pkt 13–14).</summary>
public sealed record SumaStawki(string StawkaVat, decimal Netto, decimal Vat, decimal Brutto);

public sealed record DanePozycjiFaktury(string? Nazwa, string? Jednostka, decimal Ilosc, decimal CenaJednostkowa, string? StawkaVat, string? Pkwiu = null);

public sealed record DaneFaktury(
    DateOnly DataWystawienia,
    DateOnly? DataSprzedazy,
    StronaFaktury? Sprzedawca,
    StronaFaktury? Nabywca,
    Guid? KontrahentId,
    MetodaLiczeniaFaktury MetodaLiczenia,
    MetodaSumowaniaVat MetodaSumowaniaVat,
    IReadOnlyList<DanePozycjiFaktury>? Pozycje,
    bool MechanizmPodzielonejPlatnosci = false,
    string? PodstawaZwolnieniaKod = null,
    string? PodstawaZwolnienia = null,
    DateOnly? TerminPlatnosci = null,
    string? Uwagi = null,
    PrzyczynaKorekty? PrzyczynaKorekty = null,
    string Waluta = Faktura.WalutaKrajowa,
    KursFaktury? Kurs = null);

/// <summary>
/// Faktura VAT (etap 05a-2, ADR-073): szkic edytowalny → wystawiona (numer bez luk nadany przy wystawieniu; treść zamrożona, zmiana tylko korektą — 05b).
/// Wyliczenia wg art. 106e ust. 1 pkt 11–15, ust. 7–11 z zasadami z danych reguł; stawki to klucze z reguły <c>vat.stawki</c> — liczbowy klucz to procent,
/// klucze z <see cref="ZasadyFakturyVat.StawkiZwolnione"/> oznaczają sprzedaż zwolnioną (wymaga podstawy prawnej, pkt 19). Faktura w walucie obcej ma kurs i kwoty w złotych (ADR-076).
/// </summary>
public sealed class Faktura : AggregateRoot<FakturaId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 512;
    public const int MaksymalnaDlugoscPozycji = 256;
    public const int MaksymalnaDlugoscJednostki = 20;
    public const int MaksymalnaDlugoscStawki = 10;
    public const int MaksymalnaDlugoscPodstawy = 256;
    public const int MaksymalnaDlugoscUwag = 3500;
    public const int MaksymalnaDlugoscPrzyczyny = 256;
    public const int MaksymalnaDlugoscAdresu = 512;
    public const int MaksymalnaLiczbaPozycji = 500;
    public const decimal MaksymalnaKwota = 999_999_999_999m;
    public const int MiejscaIlosci = 4;
    public const int MiejscaCeny = 4;
    public const string WalutaKrajowa = "PLN";

    private List<PozycjaFaktury> _pozycje = [];
    private List<SumaStawki> _podsumowanie = [];

    private Faktura()
        : base(new FakturaId(Guid.AllBitsSet))
    {
    }

    private Faktura(FakturaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Kod typu dokumentu z rejestru typów (np. <c>FV</c>).</summary>
    public string TypDokumentu { get; private set; } = string.Empty;

    public StatusFaktury Status { get; private set; }

    public string? Numer { get; private set; }

    public DateOnly DataWystawienia { get; private set; }

    public DateOnly? DataSprzedazy { get; private set; }

    public StronaFaktury? Sprzedawca { get; private set; }

    public StronaFaktury? Nabywca { get; private set; }

    public Guid? KontrahentId { get; private set; }

    public MetodaLiczeniaFaktury MetodaLiczenia { get; private set; }

    public MetodaSumowaniaVat MetodaSumowaniaVat { get; private set; }

    public string Waluta { get; private set; } = WalutaKrajowa;

    /// <summary>Kurs przeliczenia na złote; <c>null</c> dla faktury w PLN oraz szkicu, dla którego kursu jeszcze nie ustalono.</summary>
    public KursFaktury? Kurs { get; private set; }

    /// <summary>Podsumowanie stawek w złotych: dla PLN to samo co <see cref="Podsumowanie"/>, w walucie bez kursu — <c>null</c>.</summary>
    public IReadOnlyList<SumaStawki>? PodsumowaniePln => Waluta == WalutaKrajowa
        ? _podsumowanie
        : Kurs is { } k
            ? [.. _podsumowanie.Select(s => (s.StawkaVat, Netto: k.NaZlote(s.Netto), Vat: k.NaZlote(s.Vat))).Select(s => new SumaStawki(s.StawkaVat, s.Netto, s.Vat, s.Netto + s.Vat))]
            : null;

    public bool MechanizmPodzielonejPlatnosci { get; private set; }

    public string? PodstawaZwolnieniaKod { get; private set; }

    public string? PodstawaZwolnienia { get; private set; }

    public DateOnly? TerminPlatnosci { get; private set; }

    public string? Uwagi { get; private set; }

    public decimal NettoRazem { get; private set; }

    public decimal VatRazem { get; private set; }

    /// <summary>Kwota należności ogółem (art. 106e ust. 1 pkt 15).</summary>
    public decimal BruttoRazem { get; private set; }

    public IReadOnlyList<PozycjaFaktury> Pozycje => _pozycje;

    public IReadOnlyList<SumaStawki> Podsumowanie => _podsumowanie;

    /// <summary>Faktura pierwotna, której dotyczy korekta (zawsze korzeń łańcucha korekt); <c>null</c> dla zwykłej faktury.</summary>
    public Guid? KorygowanaFakturaId { get; private set; }

    /// <summary>Kolejny numer korekty tej samej faktury pierwotnej (1, 2, …) — unikalny w bazie, więc naraz istnieje najwyżej jeden szkic korekty.</summary>
    public int? NrKorekty { get; private set; }

    public DaneKorektyFaktury? Korekta { get; private set; }

    /// <summary>Podsumowanie stawek po uwzględnieniu dokumentu: dla korekty stan po korekcie, dla zwykłej faktury to samo co <see cref="Podsumowanie"/>.</summary>
    public IReadOnlyList<SumaStawki> PodsumowaniePo => Korekta is null ? _podsumowanie : Zloz(Korekta.PodsumowaniePrzed, _podsumowanie, 1);

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? WystawionoO { get; private set; }

    public static Result<Faktura> UtworzSzkic(FakturaId id, TenantId tenantId, string typDokumentu, DaneFaktury dane, ZasadyFakturyVat zasady, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        if (string.IsNullOrWhiteSpace(typDokumentu))
        {
            return Error.Validation("faktura.typ", "Typ dokumentu jest wymagany.");
        }

        var faktura = new Faktura(id) { TenantId = tenantId, TypDokumentu = typDokumentu.Trim().ToUpperInvariant(), Status = StatusFaktury.Szkic, UtworzonoO = teraz };
        var wynik = faktura.Ustaw(dane, zasady);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        faktura.Raise(new FakturaUtworzona(tenantId.Value, id.Value, faktura.TypDokumentu));
        return faktura;
    }

    /// <summary>
    /// Szkic faktury korygującej (art. 106j): kopiuje stan po ostatniej korekcie (albo fakturę pierwotną) jako „przed” i jako punkt wyjścia „po”.
    /// Sprzedawca i sposób liczenia pochodzą z faktury pierwotnej, więc różnice liczone są tą samą metodą.
    /// </summary>
    public static Result<Faktura> UtworzKorekte(
        FakturaId id, string typDokumentu, Faktura pierwotna, Faktura? ostatniaKorekta, DateOnly dataWystawienia, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(pierwotna);
        ArgumentException.ThrowIfNullOrWhiteSpace(typDokumentu);
        if (pierwotna.Status != StatusFaktury.Wystawiona || pierwotna.Korekta is not null)
        {
            return Error.BusinessRule("faktura.korekta_niedozwolona", "Korektę wystawia się do wystawionej faktury (szkic można po prostu zmienić).");
        }

        if (ostatniaKorekta is { Status: StatusFaktury.Szkic })
        {
            return Error.Conflict("faktura.korekta_w_toku", "Faktura ma już szkic korekty — wystaw go albo usuń.");
        }

        if (ostatniaKorekta is not null && ostatniaKorekta.KorygowanaFakturaId != pierwotna.Id.Value)
        {
            throw new ArgumentException("Korekta dotyczy innej faktury.", nameof(ostatniaKorekta));
        }

        var baza = ostatniaKorekta ?? pierwotna;
        if (dataWystawienia < baza.DataWystawienia)
        {
            return DataKorekty();
        }

        var korekta = new Faktura(id)
        {
            TenantId = pierwotna.TenantId,
            TypDokumentu = typDokumentu.Trim().ToUpperInvariant(),
            Status = StatusFaktury.Szkic,
            UtworzonoO = teraz,
            KorygowanaFakturaId = pierwotna.Id.Value,
            NrKorekty = (ostatniaKorekta?.NrKorekty ?? 0) + 1,
            Korekta = new DaneKorektyFaktury(
                pierwotna.Numer!, pierwotna.DataWystawienia, pierwotna.DataSprzedazy, null, null, baza.Nabywca, [.. baza._pozycje], baza.PodsumowaniePo),
            DataWystawienia = dataWystawienia,
            DataSprzedazy = baza.DataSprzedazy ?? pierwotna.DataWystawienia,
            Sprzedawca = pierwotna.Sprzedawca,
            Nabywca = baza.Nabywca,
            KontrahentId = baza.KontrahentId,
            MetodaLiczenia = pierwotna.MetodaLiczenia,
            MetodaSumowaniaVat = pierwotna.MetodaSumowaniaVat,
            Waluta = pierwotna.Waluta,
            Kurs = pierwotna.Kurs,
            MechanizmPodzielonejPlatnosci = baza.MechanizmPodzielonejPlatnosci,
            PodstawaZwolnieniaKod = baza.PodstawaZwolnieniaKod,
            PodstawaZwolnienia = baza.PodstawaZwolnienia,
            _pozycje = [.. baza._pozycje],
        };
        korekta.Raise(new FakturaUtworzona(korekta.TenantId.Value, id.Value, korekta.TypDokumentu));
        return korekta;
    }

    /// <summary>Podgląd zmian szkicu bez naruszania encji (dla korekty z tym samym stanem „przed”).</summary>
    public Result<Faktura> Podglad(DaneFaktury dane, ZasadyFakturyVat zasady)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        var kopia = new Faktura(Id)
        {
            TenantId = TenantId, TypDokumentu = TypDokumentu, Status = StatusFaktury.Szkic, UtworzonoO = UtworzonoO, KorygowanaFakturaId = KorygowanaFakturaId,
            NrKorekty = NrKorekty, Korekta = Korekta, Waluta = Waluta, Kurs = Kurs, MetodaLiczenia = MetodaLiczenia, MetodaSumowaniaVat = MetodaSumowaniaVat,
        };
        var wynik = kopia.Ustaw(dane, zasady);
        return wynik.IsFailure ? wynik.Error : kopia;
    }

    public Result Zmien(DaneFaktury dane, ZasadyFakturyVat zasady)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        if (Status != StatusFaktury.Szkic)
        {
            return Wystawiona();
        }

        var wynik = Ustaw(dane, zasady);
        if (wynik.IsSuccess)
        {
            Raise(new FakturaZmieniona(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    /// <summary>Sprawdza kompletność wymaganą do wystawienia (bez nadawania numeru) — wywoływane przed pobraniem numeru, by błąd nie zużył numeru.</summary>
    public Result SprawdzGotowoscDoWystawienia(ZasadyFakturyVat zasady)
    {
        ArgumentNullException.ThrowIfNull(zasady);
        if (Status != StatusFaktury.Szkic)
        {
            return Wystawiona();
        }

        var bledy = new Dictionary<string, string[]>();
        if (Sprzedawca is null)
        {
            bledy["sprzedawca"] = ["Brak danych sprzedawcy (uzupełnij profil firmy)."];
        }
        else if (string.IsNullOrEmpty(Sprzedawca.Nip))
        {
            bledy["sprzedawca"] = ["Sprzedawca musi mieć numer identyfikacji podatkowej (art. 106e ust. 1 pkt 4)."];
        }

        if (Nabywca is null)
        {
            bledy["nabywca"] = ["Wskaż nabywcę (art. 106e ust. 1 pkt 3)."];
        }

        if (Korekta is null && _pozycje.Count == 0)
        {
            bledy["pozycje"] = ["Faktura musi mieć co najmniej jedną pozycję."];
        }

        if (Korekta is { Przyczyna: null })
        {
            bledy["przyczynaKorektyKod"] = ["Wskaż przyczynę korekty — od niej zależy okres ujęcia."];
        }

        if (Waluta != WalutaKrajowa && Kurs is null)
        {
            bledy["kursReczny"] = ["Brak kursu waluty — pobierz go ponownie albo podaj ręcznie z uzasadnieniem."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("faktura.niekompletna", "Faktura nie zawiera danych wymaganych do wystawienia.", bledy);
        }

        if (Korekta is { } k && k.Przyczyna!.Opis is null && _pozycje.SequenceEqual(k.PozycjePrzed) && Nabywca == k.NabywcaPrzed)
        {
            return Error.BusinessRule("faktura.korekta_bez_zmian", "Korekta niczego nie zmienia — popraw pozycje lub nabywcę albo opisz korygowaną treść.");
        }

        return SprawdzZwolnienie(zasady);
    }

    /// <summary>Wystawienie: nadanie numeru (z serii, w transakcji wywołującego) i zamrożenie treści.</summary>
    public Result Wystaw(string numer, ZasadyFakturyVat zasady, DateTimeOffset teraz)
    {
        var gotowosc = SprawdzGotowoscDoWystawienia(zasady);
        if (gotowosc.IsFailure)
        {
            return gotowosc;
        }

        if (string.IsNullOrWhiteSpace(numer))
        {
            return Error.Validation("faktura.numer", "Numer faktury jest wymagany.");
        }

        Numer = numer.Trim();
        Status = StatusFaktury.Wystawiona;
        WystawionoO = teraz;
        Raise(new FakturaWystawiona(
            TenantId.Value, Id.Value, TypDokumentu, Numer, DataWystawienia, DataSprzedazy, KontrahentId, Waluta, NettoRazem, VatRazem, BruttoRazem));
        return Result.Success();
    }

    /// <summary>Ustala kurs szkicu w walucie obcej (automat przy wystawieniu); kursu ręcznego i kursu korekty nie nadpisuje.</summary>
    public Result UstalKurs(KursFaktury kurs)
    {
        ArgumentNullException.ThrowIfNull(kurs);
        if (Status != StatusFaktury.Szkic)
        {
            return Wystawiona();
        }

        if (Waluta != WalutaKrajowa && Korekta is null && Kurs is not { CzyReczny: true })
        {
            Kurs = kurs;
        }

        return Result.Success();
    }

    /// <summary>Usunięcie dozwolone wyłącznie dla szkicu (szkic nie ma numeru, więc nie powstaje luka).</summary>
    public Result OznaczUsuniecieSzkicu()
    {
        if (Status != StatusFaktury.Szkic)
        {
            return Wystawiona();
        }

        Raise(new SzkicFakturyUsuniety(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>
    /// Wyliczenie wartości pozycji i podsumowania stawek (czyste — do podglądu i testów). Zaokrąglenie wg <see cref="ZasadyFakturyVat.Zaokraglij"/> (art. 106e ust. 11).
    /// </summary>
    public static (IReadOnlyList<PozycjaFaktury> Pozycje, IReadOnlyList<SumaStawki> Podsumowanie) Przelicz(
        IReadOnlyList<DanePozycjiFaktury> pozycje, MetodaLiczeniaFaktury metoda, MetodaSumowaniaVat sumowanie, ZasadyFakturyVat zasady)
    {
        ArgumentNullException.ThrowIfNull(pozycje);
        ArgumentNullException.ThrowIfNull(zasady);
        var wynik = new List<PozycjaFaktury>(pozycje.Count);
        var lp = 0;
        foreach (var p in pozycje)
        {
            var stawka = NormalizujStawke(p.StawkaVat)!;
            var wartosc = zasady.Zaokraglij(p.Ilosc * p.CenaJednostkowa);
            decimal? kwotaVat = sumowanie == MetodaSumowaniaVat.SumaPozycji ? KwotaPodatku(wartosc, stawka, metoda, zasady) : null;
            wynik.Add(new PozycjaFaktury(++lp, p.Nazwa!.Trim(), Pusty(p.Jednostka), p.Ilosc, p.CenaJednostkowa, stawka, wartosc, kwotaVat, Pusty(p.Pkwiu)));
        }

        var sumy = new List<SumaStawki>();
        foreach (var grupa in wynik.GroupBy(p => p.StawkaVat, StringComparer.Ordinal).OrderBy(g => KolejnoscStawki(g.Key, zasady)).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var wartosc = grupa.Sum(p => p.Wartosc);
            var vat = sumowanie == MetodaSumowaniaVat.SumaPozycji
                ? grupa.Sum(p => p.KwotaVat ?? 0m)
                : KwotaPodatku(wartosc, grupa.Key, metoda, zasady);
            sumy.Add(metoda == MetodaLiczeniaFaktury.OdNetto
                ? new SumaStawki(grupa.Key, wartosc, vat, wartosc + vat)
                : new SumaStawki(grupa.Key, wartosc - vat, vat, wartosc));
        }

        return (wynik, sumy);
    }

    /// <summary>Procent stawki z klucza reguły (liczbowy klucz) albo <c>null</c> dla klucza nieliczbowego (np. sprzedaż zwolniona).</summary>
    public static decimal? ProcentStawki(string stawka) =>
        decimal.TryParse(stawka, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var procent) ? procent : null;

    public static string? NormalizujStawke(string? stawka) => string.IsNullOrWhiteSpace(stawka) ? null : stawka.Trim().ToLowerInvariant();

    /// <summary>Suma (<paramref name="znak"/> = 1) albo różnica (−1) podsumowań per stawka; stawki o samych zerach są pomijane.</summary>
    private static List<SumaStawki> Zloz(IReadOnlyList<SumaStawki> a, IReadOnlyList<SumaStawki> b, int znak)
    {
        var wynik = new List<SumaStawki>();
        foreach (var stawka in a.Concat(b).Select(s => s.StawkaVat).Distinct(StringComparer.Ordinal)
            .OrderByDescending(s => ProcentStawki(s) ?? -1m).ThenBy(s => s, StringComparer.Ordinal))
        {
            var x = a.FirstOrDefault(s => s.StawkaVat == stawka);
            var y = b.FirstOrDefault(s => s.StawkaVat == stawka);
            var netto = (x?.Netto ?? 0m) + (znak * (y?.Netto ?? 0m));
            var vat = (x?.Vat ?? 0m) + (znak * (y?.Vat ?? 0m));
            if (netto != 0m || vat != 0m)
            {
                wynik.Add(new SumaStawki(stawka, netto, vat, netto + vat));
            }
        }

        return wynik;
    }

    private static Error DataKorekty() => Error.Validation(
        "faktura.korekta_data", "Data korekty nie może być wcześniejsza niż data korygowanego dokumentu.",
        new Dictionary<string, string[]> { ["dataWystawienia"] = ["Data korekty nie może być wcześniejsza niż data korygowanego dokumentu."] });

    private static decimal KwotaPodatku(decimal wartosc, string stawka, MetodaLiczeniaFaktury metoda, ZasadyFakturyVat zasady)
    {
        if (ProcentStawki(stawka) is not { } procent || procent == 0m)
        {
            return 0m;
        }

        // Od netto: netto × SP / 100 (pkt 14); od brutto: WB × SP / (100 + SP) (ust. 7).
        return metoda == MetodaLiczeniaFaktury.OdNetto
            ? zasady.Zaokraglij(wartosc * procent / 100m)
            : zasady.Zaokraglij(wartosc * procent / (100m + procent));
    }

    private static decimal KolejnoscStawki(string stawka, ZasadyFakturyVat zasady) =>
        ProcentStawki(stawka) is { } procent ? -procent : zasady.CzyZwolniona(stawka) ? 1m : 2m;

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static Error Wystawiona() =>
        Error.BusinessRule("faktura.wystawiona", "Faktura jest wystawiona — zmiana treści jest możliwa wyłącznie fakturą korygującą.");

    private Result SprawdzZwolnienie(ZasadyFakturyVat zasady)
    {
        var maZwolnione = _pozycje.Any(p => zasady.CzyZwolniona(p.StawkaVat));
        if (maZwolnione && (PodstawaZwolnieniaKod is null || PodstawaZwolnienia is null))
        {
            return Error.Validation(
                "faktura.podstawa_zwolnienia", "Sprzedaż zwolniona wymaga wskazania podstawy prawnej zwolnienia (art. 106e ust. 1 pkt 19).",
                new Dictionary<string, string[]> { ["podstawaZwolnienia"] = ["Wskaż podstawę prawną zwolnienia."] });
        }

        return Result.Success();
    }

    private static Dictionary<string, string[]> WalidujStrone(StronaFaktury? s, string pole, bool wymagana, Dictionary<string, string[]> bledy)
    {
        if (s is null)
        {
            if (wymagana)
            {
                bledy[pole] = ["Dane strony są wymagane."];
            }

            return bledy;
        }

        if (string.IsNullOrWhiteSpace(s.Nazwa) || s.Nazwa.Length > MaksymalnaDlugoscNazwy)
        {
            bledy[$"{pole}.nazwa"] = [$"Nazwa jest wymagana (najwyżej {MaksymalnaDlugoscNazwy} znaków)."];
        }

        if (string.IsNullOrWhiteSpace(s.KodKraju) || s.KodKraju.Trim().Length != 2)
        {
            bledy[$"{pole}.kodKraju"] = ["Kod kraju: dwie litery (ISO 3166-1)."];
        }

        if (string.IsNullOrWhiteSpace(s.AdresL1) || s.AdresL1.Length > MaksymalnaDlugoscAdresu || s.AdresL2 is { Length: > MaksymalnaDlugoscAdresu })
        {
            bledy[$"{pole}.adres"] = ["Adres jest wymagany (art. 106e ust. 1 pkt 3)."];
        }

        return bledy;
    }

    private void WalidujWalute(DaneFaktury d, Dictionary<string, string[]> bledy)
    {
        if (d.Waluta is not { Length: 3 } || !d.Waluta.All(char.IsAsciiLetterUpper))
        {
            bledy["waluta"] = ["Kod waluty to 3 wielkie litery (ISO 4217)."];
        }
        else if (d.Waluta == WalutaKrajowa && d.Kurs is not null)
        {
            bledy["kursReczny"] = ["Kurs podaje się tylko dla faktury w walucie obcej."];
        }
        else if (Korekta is not null && (d.Waluta != Waluta || d.Kurs != Kurs))
        {
            bledy["waluta"] = ["Korekta jest w walucie i po kursie faktury pierwotnej."];
        }

        if (d.Kurs is { } kurs && (kurs.Kurs <= 0m || kurs.Kurs > KursFaktury.MaksymalnyKurs || decimal.Round(kurs.Kurs, KursFaktury.MiejscaKursu) != kurs.Kurs))
        {
            bledy["kursReczny"] = [$"Kurs musi być dodatni (najwyżej {KursFaktury.MiejscaKursu} miejsc po przecinku)."];
        }

        if (d.Kurs is { CzyReczny: true } reczny && (string.IsNullOrWhiteSpace(reczny.Uzasadnienie) || reczny.Uzasadnienie.Length > KursFaktury.MaksymalnaDlugoscUzasadnienia))
        {
            bledy["kursUzasadnienie"] = ["Kurs podany ręcznie wymaga uzasadnienia (najwyżej 256 znaków)."];
        }
    }

    private Result Ustaw(DaneFaktury d, ZasadyFakturyVat zasady)
    {
        var bledy = new Dictionary<string, string[]>();
        if (d.DataSprzedazy is { } sprzedaz && (sprzedaz.Year < 2000 || sprzedaz > d.DataWystawienia.AddYears(1)))
        {
            bledy["dataSprzedazy"] = ["Data sprzedaży jest poza dopuszczalnym zakresem."];
        }

        if (d.DataWystawienia.Year < 2000)
        {
            bledy["dataWystawienia"] = ["Data wystawienia jest poza dopuszczalnym zakresem."];
        }

        if (d.TerminPlatnosci is { } termin && termin < d.DataWystawienia.AddYears(-1))
        {
            bledy["terminPlatnosci"] = ["Termin płatności jest poza dopuszczalnym zakresem."];
        }

        if (!Enum.IsDefined(d.MetodaLiczenia))
        {
            bledy["metodaLiczenia"] = ["Metoda liczenia: OdNetto lub OdBrutto."];
        }

        if (!Enum.IsDefined(d.MetodaSumowaniaVat) || !zasady.CzyMetodaDozwolona(d.MetodaSumowaniaVat))
        {
            bledy["metodaSumowaniaVat"] = [$"Dozwolone metody ustalania kwoty podatku: {string.Join(", ", zasady.MetodyVatDozwolone)}."];
        }

        if (Korekta is null && d.PrzyczynaKorekty is not null)
        {
            bledy["przyczynaKorektyKod"] = ["Przyczynę korekty podaje się tylko na fakturze korygującej."];
        }

        if (d.PrzyczynaKorekty?.Opis is { Length: > MaksymalnaDlugoscPrzyczyny })
        {
            bledy["przyczynaKorektyOpis"] = [$"Opis przyczyny: najwyżej {MaksymalnaDlugoscPrzyczyny} znaków."];
        }

        if (Korekta is not null && (d.MetodaLiczenia != MetodaLiczenia || d.MetodaSumowaniaVat != MetodaSumowaniaVat))
        {
            bledy["metodaLiczenia"] = ["Korekta liczona jest tą samą metodą co faktura pierwotna."];
        }

        if (Korekta is { } korygowana && d.DataWystawienia < korygowana.KorygowanaDataWystawienia)
        {
            return DataKorekty();
        }

        WalidujWalute(d, bledy);
        WalidujStrone(d.Sprzedawca, "sprzedawca", false, bledy);
        WalidujStrone(d.Nabywca, "nabywca", false, bledy);

        var pozycje = d.Pozycje ?? [];
        if (pozycje.Count > MaksymalnaLiczbaPozycji)
        {
            bledy["pozycje"] = [$"Faktura może mieć najwyżej {MaksymalnaLiczbaPozycji} pozycji."];
        }

        for (var i = 0; i < pozycje.Count; i++)
        {
            var p = pozycje[i];
            if (string.IsNullOrWhiteSpace(p.Nazwa) || p.Nazwa.Trim().Length > MaksymalnaDlugoscPozycji)
            {
                bledy[$"pozycje[{i}].nazwa"] = [$"Nazwa towaru lub usługi jest wymagana (najwyżej {MaksymalnaDlugoscPozycji} znaków)."];
            }

            // Ilość 0 tylko na korekcie (pełny zwrot pozycji przy zachowaniu jej w wykazie).
            if (p.Ilosc < 0m || (p.Ilosc == 0m && Korekta is null) || p.Ilosc > MaksymalnaKwota || decimal.Round(p.Ilosc, MiejscaIlosci) != p.Ilosc)
            {
                bledy[$"pozycje[{i}].ilosc"] = [$"Ilość musi być dodatnia (najwyżej {MiejscaIlosci} miejsca po przecinku)."];
            }

            if (p.CenaJednostkowa < 0m || p.CenaJednostkowa > MaksymalnaKwota || decimal.Round(p.CenaJednostkowa, MiejscaCeny) != p.CenaJednostkowa)
            {
                bledy[$"pozycje[{i}].cenaJednostkowa"] = [$"Cena jednostkowa nie może być ujemna (najwyżej {MiejscaCeny} miejsca po przecinku)."];
            }

            if (p.Jednostka is { Length: > MaksymalnaDlugoscJednostki })
            {
                bledy[$"pozycje[{i}].jednostka"] = [$"Jednostka: najwyżej {MaksymalnaDlugoscJednostki} znaków."];
            }

            var stawka = NormalizujStawke(p.StawkaVat);
            if (stawka is null || stawka.Length > MaksymalnaDlugoscStawki || (ProcentStawki(stawka) is null && !zasady.CzyZwolniona(stawka)))
            {
                bledy[$"pozycje[{i}].stawkaVat"] = ["Stawka VAT jest wymagana (klucz z reguł vat.stawki)."];
            }
        }

        var kodZw = Pusty(d.PodstawaZwolnieniaKod);
        var podstawa = Pusty(d.PodstawaZwolnienia);
        if (podstawa is { Length: > MaksymalnaDlugoscPodstawy } || kodZw is { Length: > 32 } || (kodZw is null) != (podstawa is null))
        {
            bledy["podstawaZwolnienia"] = ["Podstawa zwolnienia: kod i treść przepisu podawane razem (najwyżej 256 znaków)."];
        }

        if (d.Uwagi is { Length: > MaksymalnaDlugoscUwag })
        {
            bledy["uwagi"] = [$"Uwagi: najwyżej {MaksymalnaDlugoscUwag} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("faktura.niepoprawna", "Dane faktury są niepoprawne.", bledy);
        }

        var (wyliczone, podsumowanie) = Przelicz(pozycje, d.MetodaLiczenia, d.MetodaSumowaniaVat, zasady);
        if (podsumowanie.Sum(s => s.Brutto) > MaksymalnaKwota)
        {
            return Error.Validation("faktura.niepoprawna", "Kwota faktury przekracza dopuszczalny zakres.");
        }

        if (Korekta is not null)
        {
            podsumowanie = Zloz(podsumowanie, Korekta.PodsumowaniePrzed, -1);
            Korekta = Korekta with { Przyczyna = d.PrzyczynaKorekty is { } p ? p with { Opis = Pusty(p.Opis) } : null };
        }

        DataWystawienia = d.DataWystawienia;
        DataSprzedazy = d.DataSprzedazy;
        Sprzedawca = Normalizuj(d.Sprzedawca);
        Nabywca = Normalizuj(d.Nabywca);
        KontrahentId = d.KontrahentId;
        Waluta = d.Waluta;
        Kurs = d.Kurs;
        MetodaLiczenia = d.MetodaLiczenia;
        MetodaSumowaniaVat = d.MetodaSumowaniaVat;
        MechanizmPodzielonejPlatnosci = d.MechanizmPodzielonejPlatnosci;
        PodstawaZwolnieniaKod = kodZw;
        PodstawaZwolnienia = podstawa;
        TerminPlatnosci = d.TerminPlatnosci;
        Uwagi = Pusty(d.Uwagi);
        _pozycje = [.. wyliczone];
        _podsumowanie = [.. podsumowanie];
        NettoRazem = podsumowanie.Sum(s => s.Netto);
        VatRazem = podsumowanie.Sum(s => s.Vat);
        BruttoRazem = podsumowanie.Sum(s => s.Brutto);
        return Result.Success();
    }

    private static StronaFaktury? Normalizuj(StronaFaktury? s) => s is null
        ? null
        : new StronaFaktury(s.Nazwa.Trim(), Pusty(s.Nip)?.Replace("-", string.Empty, StringComparison.Ordinal), s.KodKraju.Trim().ToUpperInvariant(), s.AdresL1.Trim(), Pusty(s.AdresL2));
}
