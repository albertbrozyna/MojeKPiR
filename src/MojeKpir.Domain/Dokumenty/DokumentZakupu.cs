using System.Text;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Dokumenty;

public readonly record struct DokumentZakupuId(Guid Value) : IStronglyTypedId;

[EventContract("zakup.created", 1)]
public sealed record DokumentZakupuUtworzony(Guid TenantId, Guid DokumentId) : IDomainEvent;

[EventContract("zakup.changed", 1)]
public sealed record DokumentZakupuZmieniony(Guid TenantId, Guid DokumentId) : IDomainEvent;

[EventContract("zakup.deleted", 1)]
public sealed record DokumentZakupuUsuniety(Guid TenantId, Guid DokumentId) : IDomainEvent;

/// <summary>Kwoty w walucie dokumentu; <paramref name="KosztRazem"/> i <paramref name="VatOdliczony"/> w złotych.</summary>
[EventContract("zakup.approved", 1)]
public sealed record DokumentZakupuZatwierdzony(
    Guid TenantId, Guid DokumentId, string TypDokumentu, string NumerObcy, DateOnly DataWystawienia, string Waluta, decimal Brutto, decimal VatOdliczony, decimal KosztRazem)
    : IDomainEvent;

[EventContract("zakup.cancelled", 1)]
public sealed record DokumentZakupuAnulowany(Guid TenantId, Guid DokumentId) : IDomainEvent;

public enum StatusDokumentuZakupu
{
    Szkic = 1,
    Zatwierdzony = 2,
    Anulowany = 3,
}

/// <summary>
/// Przypisanie pozycji do obiektu kosztu z innego modułu (np. pojazdu): <paramref name="Wydatek"/> to kod „moduł.rodzaj”, a <paramref name="Limit"/>
/// i <paramref name="Wartosc"/> — proporcja, w jakiej koszt zostaje kosztem podatkowym (migawka z dnia zapisu; <c>null</c> — bez ograniczenia).
/// </summary>
public sealed record PrzypisanieKosztu(Guid ObiektId, string Wydatek, string Nazwa, decimal? Limit = null, decimal? Wartosc = null)
{
    public const int MaksymalnaDlugoscWydatku = 80;

    /// <summary>Kwota ograniczona proporcją, bez zaokrąglenia ułamka w połowie rachunku.</summary>
    public decimal Ogranicz(decimal kwota) => Limit is { } limit && Wartosc is { } wartosc && limit < wartosc ? kwota * limit / wartosc : kwota;
}

/// <summary>
/// Pozycja dokumentu zakupu: kwoty z dokumentu (w jego walucie), rozbicie podatku i koszt w złotych. Pole księgi i procenty są migawką kategorii —
/// późniejsza zmiana kategorii nie zmienia dokumentu.
/// </summary>
public sealed record PozycjaZakupu(
    int Lp, string Opis, string KategoriaKod, string PoleKpir, string? StawkaVat, decimal Netto, decimal Vat, decimal ProcentVat, decimal ProcentKup,
    decimal? VatOdliczony, decimal? KwotaKosztu, decimal? Ilosc = null, string? Jednostka = null, decimal? CenaJednostkowa = null)
{
    /// <summary>Podstawa opodatkowania w złotych; tylko gdy podatek rozlicza nabywca.</summary>
    public decimal? PodstawaVat { get; init; }

    /// <summary>Podatek należny w złotych obliczony przez nabywcę; <c>null</c> — podatek wykazał dostawca albo brak kursu.</summary>
    public decimal? VatNalezny { get; init; }

    public PrzypisanieKosztu? Przypisanie { get; init; }

    public decimal Brutto => Netto + Vat;
}

public sealed record DanePozycjiZakupu(
    string? Opis, string KategoriaKod, string PoleKpir, string? StawkaVat, decimal Netto, decimal Vat, decimal ProcentVat, decimal ProcentKup,
    decimal? Ilosc = null, string? Jednostka = null, decimal? CenaJednostkowa = null, PrzypisanieKosztu? Przypisanie = null);

public sealed record DaneDokumentuZakupu(
    string? NumerObcy,
    DateOnly DataWystawienia,
    DateOnly? DataSprzedazy,
    DateOnly? DataWplywu,
    DateOnly? TerminPlatnosci,
    StronaFaktury? Dostawca,
    Guid? KontrahentId,
    IReadOnlyList<DanePozycjiZakupu>? Pozycje,
    string Waluta = Faktura.WalutaKrajowa,
    KursFaktury? Kurs = null,
    string? NumerKsef = null,
    string? Uwagi = null,
    KorektaZakupu? Korekta = null,
    DowodWewnetrzny? DowodWewnetrzny = null,
    Guid? KorygowanyId = null,
    SamoobliczenieVat? Samoobliczenie = null,
    bool MechanizmPodzielonejPlatnosci = false,
    bool SprzedawcaKasowy = false,
    DateOnly? ZaplaconoDnia = null,
    string? FormaZaplaty = null);

/// <summary>
/// Dokument zakupu (05c, ADR-078): faktura, rachunek albo paragon z NIP otrzymany od dostawcy. Numer nadaje dostawca. Szkic jest edytowalny, zatwierdzony —
/// niezmienny (pomyłkę usuwa anulowanie i ponowne wprowadzenie). Kosztem jest wartość netto powiększona o podatek, którego nie wolno odliczyć
/// (art. 23 ust. 1 pkt 43 lit. a ustawy o PIT), razy część wydatku będąca kosztem.
/// </summary>
public sealed class DokumentZakupu : AggregateRoot<DokumentZakupuId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNumeru = 100;
    public const int MaksymalnaDlugoscNumeruKsef = 64;
    public const int MaksymalnaDlugoscOpisu = 300;
    public const int MaksymalnaDlugoscNip = 32;
    public const int MaksymalnaDlugoscPowodu = 500;
    public const int MaksymalnaLiczbaPozycji = 200;
    public const int MaksymalnaDlugoscJednostki = 20;
    public const int MaksymalnaDlugoscFormyZaplaty = 32;

    internal const string OpisProcentu = "Procent od 0 do 100, najwyżej 2 miejsca po przecinku.";

    private List<PozycjaZakupu> _pozycje = [];

    private DokumentZakupu()
        : base(new DokumentZakupuId(Guid.AllBitsSet))
    {
    }

    private DokumentZakupu(DokumentZakupuId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string TypDokumentu { get; private set; } = string.Empty;

    public StatusDokumentuZakupu Status { get; private set; }

    /// <summary>Numer nadany przez dostawcę, w pisowni z dokumentu.</summary>
    public string NumerObcy { get; private set; } = string.Empty;

    /// <summary>Numer do porównań (wielkie litery, bez białych znaków).</summary>
    public string NumerNormalny { get; private set; } = string.Empty;

    public string? NumerKsef { get; private set; }

    /// <summary>Dostawca oznaczył fakturę „mechanizm podzielonej płatności” (art. 106e ust. 1 pkt 18a ustawy o VAT) — zapłata idzie z rozbiciem na rachunek VAT.</summary>
    public bool MechanizmPodzielonejPlatnosci { get; private set; }

    /// <summary>Faktura z wyrazami „metoda kasowa”: podatek odlicza się w okresie zapłaty, bo wtedy powstaje obowiązek u sprzedawcy (art. 86 ust. 10 i art. 21 ust. 1 ustawy o VAT).</summary>
    public bool SprzedawcaKasowy { get; private set; }

    /// <summary>Dzień zapłaty całości, gdy dokument zapłacono od razu (paragon, karta). Zatwierdzenie tworzy wtedy także płatność.</summary>
    public DateOnly? ZaplaconoDnia { get; private set; }

    public string? FormaZaplaty { get; private set; }

    public StronaFaktury? Dostawca { get; private set; }

    /// <summary>NIP dostawcy do porównań (bez prefiksu PL i separatorów).</summary>
    public string? DostawcaNip { get; private set; }

    public Guid? KontrahentId { get; private set; }

    /// <summary>Dzień poniesienia kosztu (art. 22 ust. 6b ustawy o PIT).</summary>
    public DateOnly DataWystawienia { get; private set; }

    /// <summary>Rok wystawienia — zakres unikalności numeru dostawcy.</summary>
    public int Rok { get; private set; }

    public DateOnly? DataSprzedazy { get; private set; }

    /// <summary>Dzień otrzymania dokumentu (okres odliczenia VAT).</summary>
    public DateOnly? DataWplywu { get; private set; }

    public DateOnly? TerminPlatnosci { get; private set; }

    public string Waluta { get; private set; } = Faktura.WalutaKrajowa;

    public KursFaktury? Kurs { get; private set; }

    public string? Uwagi { get; private set; }

    /// <summary>Dane korekty otrzymanej od dostawcy; <c>null</c> — zwykły dokument.</summary>
    public KorektaZakupu? Korekta { get; private set; }

    /// <summary>Dokument korygowany z programu; <c>null</c> — zwykły dokument albo korekta dokumentu spoza programu.</summary>
    public Guid? KorygowanyId { get; private set; }

    /// <summary>Dane dowodu wewnętrznego; <c>null</c> — dokument obcy.</summary>
    public DowodWewnetrzny? DowodWewnetrzny { get; private set; }

    /// <summary>Rodzaj zakupu zagranicznego, od którego podatek rozlicza nabywca; <c>null</c> — zwykły zakup.</summary>
    public string? RodzajZagraniczny { get; private set; }

    /// <summary>Dzień powstania obowiązku podatkowego u nabywcy.</summary>
    public DateOnly? DzienObowiazkuVat { get; private set; }

    /// <summary>Kurs podstawy opodatkowania (art. 31a ustawy o VAT) — może być inny niż kurs kosztu.</summary>
    public KursFaktury? KursVat { get; private set; }

    /// <summary>Podatek należny w złotych; <c>null</c> — zwykły zakup albo brak kursu.</summary>
    public decimal? VatNalezny { get; private set; }

    /// <summary>Dzień, od którego dokument działa podatkowo: korekta z przyczyną następczą — dzień otrzymania, pozostałe — dzień poniesienia kosztu.</summary>
    public DateOnly DataKosztu => Korekta switch
    {
        null => DataWystawienia,
        { Przyczyna.Charakter: CharakterPrzyczynyKorekty.Pierwotna } k => k.KorygowanaData,
        _ => DataWplywu ?? DataWystawienia,
    };

    public decimal NettoRazem { get; private set; }

    public decimal VatRazem { get; private set; }

    public decimal BruttoRazem { get; private set; }

    /// <summary>Podatek do odliczenia w złotych; <c>null</c>, gdy dokument w walucie nie ma kursu.</summary>
    public decimal? VatOdliczony { get; private set; }

    /// <summary>Koszt uzyskania przychodów w złotych; <c>null</c>, gdy dokument w walucie nie ma kursu.</summary>
    public decimal? KosztRazem { get; private set; }

    /// <summary>Użytkownik potwierdził, że podobny dokument nie jest duplikatem (dotyczy bieżącej treści — zmiana kasuje potwierdzenie).</summary>
    public bool NieDuplikat { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? ZatwierdzonoO { get; private set; }

    public DateTimeOffset? AnulowanoO { get; private set; }

    public string? PowodAnulowania { get; private set; }

    public IReadOnlyList<PozycjaZakupu> Pozycje => _pozycje;

    /// <summary>Koszt w złotych wg pól wzoru księgi (pola z kwotą zero pominięte).</summary>
    public IReadOnlyDictionary<string, decimal> Koszty => _pozycje.GroupBy(p => p.PoleKpir, StringComparer.Ordinal)
        .Select(g => (g.Key, Kwota: g.Sum(p => p.KwotaKosztu ?? 0m))).Where(g => g.Kwota != 0m)
        .ToDictionary(g => g.Key, g => g.Kwota, StringComparer.Ordinal);

    /// <summary>Cały wydatek z pozycji w złotych po odjęciu odliczonego podatku — także część niebędąca kosztem podatkowym; <c>null</c>, gdy brakuje kursu.</summary>
    public decimal? WydatekNetto(PozycjaZakupu pozycja)
    {
        ArgumentNullException.ThrowIfNull(pozycja);
        return NaZlote(pozycja.Netto) + (RodzajZagraniczny is null ? NaZlote(pozycja.Vat) : pozycja.VatNalezny) - pozycja.VatOdliczony;
    }

    private decimal? NaZlote(decimal kwota) => Waluta == Faktura.WalutaKrajowa ? kwota : Kurs?.NaZlote(kwota);

    public static bool PoprawnyProcent(decimal procent) => procent is >= 0m and <= 100m && decimal.Round(procent, 2) == procent;

    public static string NormalizujNumer(string? numer)
    {
        var wynik = new StringBuilder();
        foreach (var c in numer ?? string.Empty)
        {
            if (!char.IsWhiteSpace(c))
            {
                wynik.Append(char.ToUpperInvariant(c));
            }
        }

        return wynik.ToString();
    }

    public static string? NormalizujNip(string? nip)
    {
        var znaki = new string([.. (nip ?? string.Empty).Where(char.IsLetterOrDigit)]).ToUpperInvariant();
        if (znaki.StartsWith("PL", StringComparison.Ordinal))
        {
            znaki = znaki[2..];
        }

        return znaki.Length == 0 ? null : znaki;
    }

    public static Result<DokumentZakupu> Utworz(DokumentZakupuId id, TenantId tenantId, string typDokumentu, DaneDokumentuZakupu dane, DateTimeOffset teraz)
    {
        var d = new DokumentZakupu(id) { TenantId = tenantId, TypDokumentu = typDokumentu, Status = StatusDokumentuZakupu.Szkic, UtworzonoO = teraz };
        var wynik = d.Ustaw(dane);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        d.Raise(new DokumentZakupuUtworzony(tenantId.Value, id.Value));
        return d;
    }

    public Result Zmien(DaneDokumentuZakupu dane)
    {
        if (Status != StatusDokumentuZakupu.Szkic)
        {
            return NieSzkic();
        }

        var wynik = Ustaw(dane);
        if (wynik.IsSuccess)
        {
            NieDuplikat = false;
            Raise(new DokumentZakupuZmieniony(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    /// <summary>Kurs ustalony ponownie przed zatwierdzeniem (szkic mógł powstać, zanim NBP ogłosił tabelę).</summary>
    public Result UstalKurs(KursFaktury kurs, KursFaktury? kursVat = null)
    {
        if (Status != StatusDokumentuZakupu.Szkic)
        {
            return NieSzkic();
        }

        Kurs = kurs;
        KursVat = RodzajZagraniczny is null ? null : kursVat ?? KursVat;
        PrzeliczKwoty([.. _pozycje.Select(p => new DanePozycjiZakupu(p.Opis, p.KategoriaKod, p.PoleKpir, p.StawkaVat, p.Netto, p.Vat, p.ProcentVat, p.ProcentKup, p.Ilosc, p.Jednostka, p.CenaJednostkowa, p.Przypisanie))]);
        return Result.Success();
    }

    public Result PotwierdzNieDuplikat()
    {
        if (Status != StatusDokumentuZakupu.Szkic)
        {
            return NieSzkic();
        }

        NieDuplikat = true;
        Raise(new DokumentZakupuZmieniony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Zatwierdza szkic; numer z serii firmy (<paramref name="numerWlasny"/>) jest wymagany dla dowodu wewnętrznego, dla dokumentów obcych pomijany.</summary>
    public Result Zatwierdz(DateTimeOffset teraz, string? numerWlasny = null)
    {
        if (Status != StatusDokumentuZakupu.Szkic)
        {
            return NieSzkic();
        }

        var bledy = new Dictionary<string, string[]>();
        if (Dostawca is null && DowodWewnetrzny is null)
        {
            bledy["kontrahentId"] = ["Dostawca jest wymagany."];
        }

        if (_pozycje.Count == 0)
        {
            bledy["pozycje"] = ["Dokument musi mieć co najmniej jedną pozycję."];
        }

        if (KosztRazem is not { } koszt || VatOdliczony is not { } vat)
        {
            bledy["kursReczny"] = ["Dokument w walucie obcej wymaga kursu."];
            koszt = vat = 0m;
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("zakup.niekompletny", "Dokument zakupu jest niekompletny.", bledy);
        }

        if (DowodWewnetrzny is not null)
        {
            if (string.IsNullOrWhiteSpace(numerWlasny) || numerWlasny.Length > MaksymalnaDlugoscNumeru)
            {
                return Error.BusinessRule("zakup.brak_numeru", "Dowód wewnętrzny musi dostać numer z serii numeracji firmy.");
            }

            NumerObcy = numerWlasny;
            NumerNormalny = NormalizujNumer(numerWlasny);
        }

        Status = StatusDokumentuZakupu.Zatwierdzony;
        ZatwierdzonoO = teraz;
        Raise(new DokumentZakupuZatwierdzony(TenantId.Value, Id.Value, TypDokumentu, NumerObcy, DataWystawienia, Waluta, BruttoRazem, vat, koszt));
        return Result.Success();
    }

    public Result Anuluj(string? powod, DateTimeOffset teraz)
    {
        if (Status != StatusDokumentuZakupu.Zatwierdzony)
        {
            return Error.BusinessRule("zakup.anulowanie_niedozwolone", "Anulować można tylko zatwierdzony dokument (szkic można usunąć).");
        }

        if (string.IsNullOrWhiteSpace(powod) || powod.Trim().Length > MaksymalnaDlugoscPowodu)
        {
            return Error.Validation(
                "zakup.powod_anulowania", "Podaj powód anulowania.", new Dictionary<string, string[]> { ["powod"] = [$"Powód jest wymagany (do {MaksymalnaDlugoscPowodu} znaków)."] });
        }

        Status = StatusDokumentuZakupu.Anulowany;
        AnulowanoO = teraz;
        PowodAnulowania = powod.Trim();
        Raise(new DokumentZakupuAnulowany(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public Result OznaczUsuniecieSzkicu()
    {
        if (Status != StatusDokumentuZakupu.Szkic)
        {
            return NieSzkic();
        }

        Raise(new DokumentZakupuUsuniety(TenantId.Value, Id.Value));
        return Result.Success();
    }

    private static Error NieSzkic() =>
        Error.BusinessRule("zakup.nie_szkic", "Dokument nie jest szkicem — zatwierdzony dokument można tylko anulować.");

    /// <summary>Kwoty ujemne występują tylko na korekcie (różnica).</summary>
    private static bool PoprawnaKwota(decimal kwota, bool korekta) =>
        kwota <= Faktura.MaksymalnaKwota && kwota >= (korekta ? -Faktura.MaksymalnaKwota : 0m) && decimal.Round(kwota, 2) == kwota;

    private static void SprawdzKorekte(DaneDokumentuZakupu d, KorektaZakupu k, Dictionary<string, string[]> bledy)
    {
        if (string.IsNullOrWhiteSpace(k.KorygowanyNumer) || k.KorygowanyNumer.Trim().Length > MaksymalnaDlugoscNumeru)
        {
            bledy["korekta.korygowanyNumer"] = [$"Numer dokumentu korygowanego jest wymagany (do {MaksymalnaDlugoscNumeru} znaków)."];
        }

        if (k.KorygowanaData > d.DataWystawienia)
        {
            bledy["korekta.korygowanaData"] = ["Dokument korygowany nie może być późniejszy niż korekta."];
        }

        if (k.Przyczyna is null)
        {
            bledy["korekta.przyczynaKod"] = ["Podaj przyczynę korekty — od niej zależy okres ujęcia."];
        }

        if (d.DataWplywu is null)
        {
            bledy["dataWplywu"] = ["Podaj dzień otrzymania korekty — od niego zależy okres ujęcia w kosztach i VAT."];
        }
    }

    private static void SprawdzSamoobliczenie(DanePozycjiZakupu p, int i, Dictionary<string, string[]> bledy)
    {
        if (p.Vat != 0m)
        {
            bledy[$"pozycje[{i}].vat"] = ["Podatek od zakupu zagranicznego oblicza program ze stawki — zostaw pole puste."];
        }

        if (string.IsNullOrWhiteSpace(p.StawkaVat))
        {
            bledy[$"pozycje[{i}].stawkaVat"] = ["Podaj stawkę właściwą w Polsce — od niej liczony jest podatek należny."];
        }
    }

    private static void SprawdzIlosc(DanePozycjiZakupu p, int i, bool dowodWewnetrzny, Dictionary<string, string[]> bledy)
    {
        if (p.Ilosc is <= 0m or > Faktura.MaksymalnaKwota)
        {
            bledy[$"pozycje[{i}].ilosc"] = ["Ilość musi być większa od zera."];
        }

        if (p.CenaJednostkowa is < 0m or > Faktura.MaksymalnaKwota)
        {
            bledy[$"pozycje[{i}].cenaJednostkowa"] = ["Cena nie może być ujemna."];
        }

        if (p.Jednostka?.Trim().Length > MaksymalnaDlugoscJednostki)
        {
            bledy[$"pozycje[{i}].jednostka"] = [$"Jednostka: do {MaksymalnaDlugoscJednostki} znaków."];
        }

        if (dowodWewnetrzny && p is { Ilosc: { } ilosc, CenaJednostkowa: { } cena } && !bledy.ContainsKey($"pozycje[{i}].ilosc") && Grosze(ilosc * cena) != p.Netto)
        {
            bledy[$"pozycje[{i}].netto"] = ["Wartość musi być iloczynem ilości i ceny jednostkowej."];
        }
    }

    private Result Ustaw(DaneDokumentuZakupu d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var bledy = new Dictionary<string, string[]>();
        var numer = d.NumerObcy?.Trim() ?? string.Empty;
        if (numer.Length > MaksymalnaDlugoscNumeru || (numer.Length == 0 && d.DowodWewnetrzny is null))
        {
            bledy["numerObcy"] = [$"Numer dokumentu dostawcy jest wymagany (do {MaksymalnaDlugoscNumeru} znaków)."];
        }

        if (d.NumerKsef?.Trim().Length > MaksymalnaDlugoscNumeruKsef)
        {
            bledy["numerKsef"] = [$"Numer KSeF: do {MaksymalnaDlugoscNumeruKsef} znaków."];
        }

        if (d.DataWplywu < d.DataWystawienia)
        {
            bledy["dataWplywu"] = ["Data wpływu nie może być wcześniejsza niż data wystawienia."];
        }

        if (d.Waluta is not { Length: 3 } || !d.Waluta.All(char.IsAsciiLetterUpper))
        {
            bledy["waluta"] = ["Kod waluty to 3 litery (ISO 4217)."];
        }

        if (d.Korekta is { } korekta)
        {
            SprawdzKorekte(d, korekta, bledy);
        }

        var nip = NormalizujNip(d.Dostawca?.Nip);
        if (nip?.Length > MaksymalnaDlugoscNip)
        {
            bledy["dostawca.nip"] = [$"Identyfikator: do {MaksymalnaDlugoscNip} znaków."];
        }

        if (d.Uwagi?.Trim().Length > Faktura.MaksymalnaDlugoscUwag)
        {
            bledy["uwagi"] = [$"Uwagi: do {Faktura.MaksymalnaDlugoscUwag} znaków."];
        }

        if (d.Kurs is { CzyReczny: true } reczny && string.IsNullOrWhiteSpace(reczny.Uzasadnienie))
        {
            bledy["kursUzasadnienie"] = ["Kurs podany ręcznie wymaga uzasadnienia."];
        }

        var pozycje = d.Pozycje ?? [];
        var opisKwoty = d.Korekta is null ? "Kwota nieujemna, najwyżej 2 miejsca po przecinku." : "Kwota różnicy, najwyżej 2 miejsca po przecinku.";
        if (pozycje.Count > MaksymalnaLiczbaPozycji)
        {
            bledy["pozycje"] = [$"Najwyżej {MaksymalnaLiczbaPozycji} pozycji."];
        }

        for (var i = 0; i < pozycje.Count; i++)
        {
            var p = pozycje[i];
            if (string.IsNullOrWhiteSpace(p.Opis) || p.Opis.Trim().Length > MaksymalnaDlugoscOpisu)
            {
                bledy[$"pozycje[{i}].opis"] = [$"Opis jest wymagany (do {MaksymalnaDlugoscOpisu} znaków)."];
            }

            SprawdzIlosc(p, i, d.DowodWewnetrzny is not null, bledy);
            if (d.Samoobliczenie is not null)
            {
                SprawdzSamoobliczenie(p, i, bledy);
            }

            if (!PoprawnaKwota(p.Netto, d.Korekta is not null))
            {
                bledy[$"pozycje[{i}].netto"] = [opisKwoty];
            }

            if (!PoprawnaKwota(p.Vat, d.Korekta is not null))
            {
                bledy[$"pozycje[{i}].vat"] = [opisKwoty];
            }
            else if (p.Vat != 0m && d.Samoobliczenie is null && d.Waluta != Faktura.WalutaKrajowa)
            {
                // Podatek na fakturze walutowej jest wykazany w złotych po kursie sprzedawcy (art. 106e ust. 11 ustawy o VAT), więc nie wolno go przeliczać własnym kursem.
                bledy[$"pozycje[{i}].vat"] = ["Dokument z polskim VAT wprowadź w złotych, wg kwot podatku podanych na dokumencie."];
            }

            if (!PoprawnyProcent(p.ProcentVat))
            {
                bledy[$"pozycje[{i}].procentVat"] = [OpisProcentu];
            }

            if (!PoprawnyProcent(p.ProcentKup))
            {
                bledy[$"pozycje[{i}].procentKup"] = [OpisProcentu];
            }
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("zakup.niepoprawny", "Dane dokumentu zakupu są niepoprawne.", bledy);
        }

        NumerObcy = d.DowodWewnetrzny is null ? numer : string.Empty;
        NumerNormalny = NormalizujNumer(NumerObcy);
        Korekta = d.Korekta is { } dk ? dk with { KorygowanyNumer = dk.KorygowanyNumer.Trim(), Przyczyna = dk.Przyczyna! with { Opis = Pusty(dk.Przyczyna.Opis) } } : null;
        KorygowanyId = Korekta is null ? null : d.KorygowanyId;
        DowodWewnetrzny = d.DowodWewnetrzny;
        NumerKsef = Pusty(d.NumerKsef);
        MechanizmPodzielonejPlatnosci = d.MechanizmPodzielonejPlatnosci;
        SprzedawcaKasowy = d.SprzedawcaKasowy;
        ZaplaconoDnia = d.ZaplaconoDnia;
        FormaZaplaty = d.ZaplaconoDnia is null ? null : Pusty(d.FormaZaplaty);
        Dostawca = d.Dostawca;
        DostawcaNip = nip;
        KontrahentId = d.KontrahentId;
        DataWystawienia = d.DataWystawienia;
        Rok = d.DataWystawienia.Year;
        DataSprzedazy = d.DataSprzedazy;
        DataWplywu = d.DataWplywu;
        TerminPlatnosci = d.TerminPlatnosci;
        Waluta = d.Waluta;
        Kurs = d.Waluta == Faktura.WalutaKrajowa ? null : d.Kurs;
        RodzajZagraniczny = d.Samoobliczenie?.Rodzaj;
        DzienObowiazkuVat = d.Samoobliczenie?.DzienObowiazku;
        KursVat = d.Waluta == Faktura.WalutaKrajowa ? null : d.Samoobliczenie?.Kurs;
        Uwagi = Pusty(d.Uwagi);
        PrzeliczKwoty(pozycje);
        return Result.Success();
    }

    private void PrzeliczKwoty(IReadOnlyList<DanePozycjiZakupu> pozycje)
    {
        _pozycje = [.. pozycje.Select((p, i) => Policz(i + 1, p))];
        NettoRazem = _pozycje.Sum(p => p.Netto);
        VatRazem = _pozycje.Sum(p => p.Vat);
        BruttoRazem = NettoRazem + VatRazem;
        var przeliczone = _pozycje.TrueForAll(p => p.KwotaKosztu is not null) && (Waluta == Faktura.WalutaKrajowa || Kurs is not null);
        VatNalezny = przeliczone && RodzajZagraniczny is not null ? _pozycje.Sum(p => p.VatNalezny ?? 0m) : null;
        VatOdliczony = przeliczone ? _pozycje.Sum(p => p.VatOdliczony ?? 0m) : null;
        KosztRazem = przeliczone ? _pozycje.Sum(p => p.KwotaKosztu ?? 0m) : null;
    }

    private PozycjaZakupu Policz(int lp, DanePozycjiZakupu p)
    {
        decimal? odliczony = null;
        decimal? koszt = null;
        decimal? podstawa = null;
        decimal? nalezny = null;
        if (RodzajZagraniczny is not null && (Waluta == Faktura.WalutaKrajowa ? p.Netto : KursVat?.NaZlote(p.Netto)) is { } doOpodatkowania)
        {
            podstawa = doOpodatkowania;
            nalezny = Grosze(doOpodatkowania * (Faktura.ProcentStawki(p.StawkaVat ?? string.Empty) ?? 0m) / 100m);
        }

        // Podatek rozliczany przez nabywcę jest naliczony tak samo jak podatek z faktury (art. 86 ust. 2 pkt 4 ustawy o VAT), a część bez prawa do odliczenia zwiększa koszt.
        if (NaZlote(p.Netto) is { } netto && (RodzajZagraniczny is null ? NaZlote(p.Vat) : nalezny) is { } vat)
        {
            odliczony = Grosze(vat * p.ProcentVat / 100m);
            var uznany = (netto + vat - odliczony.Value) * p.ProcentKup / 100m;
            koszt = Grosze(p.Przypisanie?.Ogranicz(uznany) ?? uznany);
        }

        return new PozycjaZakupu(lp, p.Opis!.Trim(), p.KategoriaKod, p.PoleKpir, Faktura.NormalizujStawke(p.StawkaVat), p.Netto, p.Vat, p.ProcentVat, p.ProcentKup, odliczony, koszt,
            p.Ilosc, Pusty(p.Jednostka), p.CenaJednostkowa)
        {
            PodstawaVat = podstawa,
            VatNalezny = nalezny,
            Przypisanie = p.Przypisanie,
        };
    }

    private static decimal Grosze(decimal kwota) => decimal.Round(kwota, 2, MidpointRounding.AwayFromZero);

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Kryterium duplikatu (rejestr — nowe kryterium to nowa klasa). Twarde blokuje zatwierdzenie, miękkie wymaga potwierdzenia użytkownika.</summary>
public interface IKryteriumDuplikatu
{
    string Kod { get; }

    bool Twarde { get; }

    bool Pasuje(DokumentZakupu dokument, DokumentZakupu inny);
}

/// <summary>Ten sam numer KSeF — ta sama faktura.</summary>
public sealed class DuplikatNumeruKsef : IKryteriumDuplikatu
{
    public string Kod => "numer_ksef";

    public bool Twarde => true;

    public bool Pasuje(DokumentZakupu dokument, DokumentZakupu inny) =>
        dokument.NumerKsef is { } numer && string.Equals(numer, inny.NumerKsef, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Ten sam NIP dostawcy i numer dokumentu w tym samym roku.</summary>
public sealed class DuplikatNumeruDostawcy : IKryteriumDuplikatu
{
    public string Kod => "numer_dostawcy";

    public bool Twarde => true;

    public bool Pasuje(DokumentZakupu dokument, DokumentZakupu inny) =>
        dokument.DostawcaNip is { } nip && nip == inny.DostawcaNip && dokument.NumerNormalny == inny.NumerNormalny && dokument.Rok == inny.Rok;
}

/// <summary>Ta sama kwota brutto u tego samego dostawcy w ciągu kilku dni (np. zła pisownia numeru).</summary>
public sealed class DuplikatKwoty : IKryteriumDuplikatu
{
    public const int MaksOdstepDni = 7;

    public string Kod => "kwota_i_data";

    public bool Twarde => false;

    public bool Pasuje(DokumentZakupu dokument, DokumentZakupu inny) =>
        dokument.BruttoRazem != 0m && dokument.BruttoRazem == inny.BruttoRazem && dokument.Waluta == inny.Waluta
        && Math.Abs(dokument.DataWystawienia.DayNumber - inny.DataWystawienia.DayNumber) <= MaksOdstepDni && TenSamDostawca(dokument, inny);

    private static bool TenSamDostawca(DokumentZakupu a, DokumentZakupu b) =>
        (a.DostawcaNip is not null && a.DostawcaNip == b.DostawcaNip)
        || (a.KontrahentId is not null && a.KontrahentId == b.KontrahentId)
        || ((a.DostawcaNip is null || b.DostawcaNip is null) && a.Dostawca is not null && b.Dostawca is not null
            && string.Equals(a.Dostawca.Nazwa.Trim(), b.Dostawca.Nazwa.Trim(), StringComparison.OrdinalIgnoreCase));
}
