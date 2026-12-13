using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Wymiana;

public readonly record struct ProfilWymianyId(Guid Value) : IStronglyTypedId;

public readonly record struct ImportWymianyId(Guid Value) : IStronglyTypedId;

public readonly record struct ZadanieEksportuId(Guid Value) : IStronglyTypedId;

/// <summary>Limity i reguły pól wymiany danych (ADR-061).</summary>
public static class ReguliWymiany
{
    public const int MaksNazwaProfilu = 80;
    public const int MaksNazwaPliku = 200;
    public const int MaksKolumn = 200;
    public const int MaksNazwaKolumny = 200;
    public const int MaksKluczPola = 100;

    public static readonly Regex KodRegex = new("^[a-z0-9][a-z0-9._-]{0,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static readonly IReadOnlyList<string> DozwoloneSeparatory = ["auto", ";", ",", "tab", "|"];

    public static readonly IReadOnlyList<string> DozwoloneKodowania = ["auto", "utf-8", "windows-1250", "iso-8859-2"];

    public static readonly IReadOnlyList<string> Tryby = ["pomin", "aktualizuj"];

    public static string? Przytnij(string? wartosc, int maks)
    {
        var t = wartosc?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        return t.Length <= maks ? t : t[..maks];
    }
}

/// <summary>
/// Opcje odczytu pliku (profil jako dane). Nie wszystkie dotyczą każdego formatu: CSV — separator, kodowanie, pominięte wiersze, nagłówek;
/// XLSX — arkusz, pominięte wiersze, nagłówek; JSON — żadne. Daty i liczby w komórkach tekstowych są interpretowane wg <see cref="FormatDaty"/>
/// i <see cref="SeparatorDziesietny"/>.
/// </summary>
public sealed record OpcjeFormatu
{
    /// <summary><c>auto</c> (wykrycie), <c>;</c>, <c>,</c>, <c>tab</c> albo <c>|</c>.</summary>
    public string Separator { get; init; } = "auto";

    /// <summary><c>auto</c> (BOM, UTF-8, w przeciwnym razie Windows-1250), <c>utf-8</c>, <c>windows-1250</c>, <c>iso-8859-2</c>.</summary>
    public string Kodowanie { get; init; } = "auto";

    public int PominWierszy { get; init; }

    public bool MaNaglowek { get; init; } = true;

    /// <summary>Wzorzec daty (<c>yyyy-MM-dd</c>, <c>dd.MM.yyyy</c>, <c>dd-MM-yyyy</c>, <c>yyyyMMdd</c>, <c>dd/MM/yyyy</c>).</summary>
    public string FormatDaty { get; init; } = "yyyy-MM-dd";

    /// <summary>Separator dziesiętny liczb w pliku: <c>,</c> albo <c>.</c> (drugi znak to separator tysięcy).</summary>
    public string SeparatorDziesietny { get; init; } = ",";

    /// <summary>Nazwa arkusza XLSX (puste = pierwszy).</summary>
    public string? Arkusz { get; init; }

    public Result Waliduj()
    {
        if (!DozwoloneZ(ReguliWymiany.DozwoloneSeparatory, Separator))
        {
            return Error.Validation("wymiana.opcje.separator", "Separator: auto, ;, ,, tab lub |.");
        }

        if (!DozwoloneZ(ReguliWymiany.DozwoloneKodowania, Kodowanie))
        {
            return Error.Validation("wymiana.opcje.kodowanie", $"Kodowanie: {string.Join(", ", ReguliWymiany.DozwoloneKodowania)}.");
        }

        if (PominWierszy is < 0 or > 100)
        {
            return Error.Validation("wymiana.opcje.pomin", "Liczba pomijanych wierszy: 0–100.");
        }

        if (SeparatorDziesietny is not ("," or "."))
        {
            return Error.Validation("wymiana.opcje.dziesietny", "Separator dziesiętny: , lub .");
        }

        if (!PoprawnyFormatDaty(FormatDaty))
        {
            return Error.Validation("wymiana.opcje.format_daty", "Format daty musi zawierać yyyy, MM i dd oraz tylko znaki yMd - . / (np. dd.MM.yyyy).");
        }

        return Arkusz is { Length: > 80 } ? Error.Validation("wymiana.opcje.arkusz", "Nazwa arkusza: do 80 znaków.") : Result.Success();
    }

    private static bool DozwoloneZ(IReadOnlyList<string> lista, string? wartosc) => wartosc is not null && lista.Contains(wartosc, StringComparer.OrdinalIgnoreCase);

    private static bool PoprawnyFormatDaty(string f) =>
        !string.IsNullOrWhiteSpace(f) && f.Length <= 20 && f.All(c => c is 'y' or 'M' or 'd' or '-' or '.' or '/')
        && f.Contains("yyyy", StringComparison.Ordinal) && f.Contains("MM", StringComparison.Ordinal) && f.Contains("dd", StringComparison.Ordinal);
}

/// <summary>
/// Profil mapowania importu zapisany przez firmę (dane, nie kod): encja + format + opcje odczytu + mapowanie kolumna pliku → klucz pola encji.
/// Kolumna to nazwa z nagłówka (bez rozróżniania wielkości liter) albo <c>#N</c> (numer kolumny od 1; wymagane bez nagłówka).
/// </summary>
public sealed class ProfilWymiany : AggregateRoot<ProfilWymianyId>, ITenantOwned
{
    private ProfilWymiany()
        : base(new ProfilWymianyId(Guid.AllBitsSet))
    {
    }

    private ProfilWymiany(ProfilWymianyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public string Encja { get; private set; } = string.Empty;

    public string Format { get; private set; } = string.Empty;

    public OpcjeFormatu Opcje { get; private set; } = new();

    /// <summary>Kolumna pliku → klucz pola encji (np. <c>nazwa</c>, <c>adres.ulica</c>, <c>pw.klucz</c>).</summary>
    public IReadOnlyDictionary<string, string> Mapowanie { get; private set; } = new Dictionary<string, string>();

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<ProfilWymiany> Utworz(
        ProfilWymianyId id, TenantId tenantId, string nazwa, string encja, string format, OpcjeFormatu opcje, IReadOnlyDictionary<string, string> mapowanie, DateTimeOffset teraz)
    {
        var p = new ProfilWymiany(id) { TenantId = tenantId, UtworzonoO = teraz };
        var wynik = p.Zmien(nazwa, encja, format, opcje, mapowanie);
        return wynik.IsFailure ? wynik.Error : p;
    }

    public Result Zmien(string nazwa, string encja, string format, OpcjeFormatu opcje, IReadOnlyDictionary<string, string> mapowanie)
    {
        ArgumentNullException.ThrowIfNull(opcje);
        ArgumentNullException.ThrowIfNull(mapowanie);
        if (string.IsNullOrWhiteSpace(nazwa) || nazwa.Trim().Length > ReguliWymiany.MaksNazwaProfilu)
        {
            return Error.Validation("wymiana.profil.nazwa", $"Nazwa profilu: 1–{ReguliWymiany.MaksNazwaProfilu} znaków.");
        }

        if (string.IsNullOrWhiteSpace(encja) || !ReguliWymiany.KodRegex.IsMatch(encja.Trim()))
        {
            return Error.Validation("wymiana.profil.encja", "Niepoprawny kod encji.");
        }

        if (string.IsNullOrWhiteSpace(format) || !ReguliWymiany.KodRegex.IsMatch(format.Trim()))
        {
            return Error.Validation("wymiana.profil.format", "Niepoprawny kod formatu.");
        }

        var opcjeWynik = opcje.Waliduj();
        if (opcjeWynik.IsFailure)
        {
            return opcjeWynik;
        }

        var mapa = WalidujMapowanie(mapowanie, opcje.MaNaglowek);
        if (mapa.IsFailure)
        {
            return mapa;
        }

        Nazwa = nazwa.Trim();
        Encja = encja.Trim();
        Format = format.Trim();
        Opcje = opcje;
        Mapowanie = new Dictionary<string, string>(mapowanie, StringComparer.OrdinalIgnoreCase);
        return Result.Success();
    }

    public static Result WalidujMapowanie(IReadOnlyDictionary<string, string> mapowanie, bool maNaglowek)
    {
        ArgumentNullException.ThrowIfNull(mapowanie);
        if (mapowanie.Count == 0 || mapowanie.Count > ReguliWymiany.MaksKolumn)
        {
            return Error.Validation("wymiana.mapowanie.liczba", $"Mapowanie: 1–{ReguliWymiany.MaksKolumn} kolumn.");
        }

        var uzyte = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (kolumna, pole) in mapowanie)
        {
            if (string.IsNullOrWhiteSpace(kolumna) || kolumna.Length > ReguliWymiany.MaksNazwaKolumny)
            {
                return Error.Validation("wymiana.mapowanie.kolumna", $"Nazwa kolumny: 1–{ReguliWymiany.MaksNazwaKolumny} znaków.");
            }

            if (string.IsNullOrWhiteSpace(pole) || pole.Length > ReguliWymiany.MaksKluczPola)
            {
                return Error.Validation("wymiana.mapowanie.pole", $"Klucz pola: 1–{ReguliWymiany.MaksKluczPola} znaków.");
            }

            if (!maNaglowek && !PoprawnyNumerKolumny(kolumna))
            {
                return Error.Validation("wymiana.mapowanie.kolumna", "Plik bez nagłówka: kolumny wskazuj numerem (#1, #2, …).");
            }

            if (kolumna.StartsWith('#') && !PoprawnyNumerKolumny(kolumna))
            {
                return Error.Validation("wymiana.mapowanie.kolumna", $"Niepoprawny numer kolumny „{kolumna}” (oczekiwano #N, N ≥ 1).");
            }

            if (!uzyte.Add(pole.Trim()))
            {
                return Error.Validation("wymiana.mapowanie.duplikat", $"Pole „{pole}” jest zmapowane do więcej niż jednej kolumny.");
            }
        }

        return Result.Success();
    }

    public static bool PoprawnyNumerKolumny(string k) =>
        k.Length is > 1 and <= 4 && k[0] == '#' && int.TryParse(k.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 1;
}

/// <summary>Dane zatwierdzonego importu (historia i idempotencja po odcisku pliku + mapowania).</summary>
public sealed record DaneImportuWymiany(
    string Encja, string Format, string NazwaPliku, string Odcisk, Guid? ProfilId, string Tryb, int Wiersze, int Utworzono, int Zaktualizowano, int Pominieto, int Bledne);

/// <summary>Rekord historii zatwierdzonego importu. Unikalny odcisk (SHA-256 pliku + mapowania + trybu) na encję: ten sam import przyjmowany jest raz.</summary>
public sealed class ImportWymiany : AggregateRoot<ImportWymianyId>, ITenantOwned
{
    private ImportWymiany()
        : base(new ImportWymianyId(Guid.AllBitsSet))
    {
    }

    private ImportWymiany(ImportWymianyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Encja { get; private set; } = string.Empty;

    public string Format { get; private set; } = string.Empty;

    public string NazwaPliku { get; private set; } = string.Empty;

    public string Odcisk { get; private set; } = string.Empty;

    public Guid? ProfilId { get; private set; }

    public string Tryb { get; private set; } = "pomin";

    public int Wiersze { get; private set; }

    public int Utworzono { get; private set; }

    public int Zaktualizowano { get; private set; }

    public int Pominieto { get; private set; }

    public int Bledne { get; private set; }

    public DateTimeOffset ZaimportowanoO { get; private set; }

    public Guid? ZaimportowalId { get; private set; }

    public static Result<ImportWymiany> Utworz(ImportWymianyId id, TenantId tenantId, DaneImportuWymiany dane, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        if (dane.Wiersze < 0 || dane.Utworzono < 0 || dane.Zaktualizowano < 0 || dane.Pominieto < 0 || dane.Bledne < 0)
        {
            return Error.Validation("wymiana.import.liczniki", "Liczniki importu nie mogą być ujemne.");
        }

        return new ImportWymiany(id)
        {
            TenantId = tenantId,
            Encja = dane.Encja,
            Format = dane.Format,
            NazwaPliku = ReguliWymiany.Przytnij(dane.NazwaPliku, ReguliWymiany.MaksNazwaPliku) ?? "plik",
            Odcisk = dane.Odcisk,
            ProfilId = dane.ProfilId,
            Tryb = dane.Tryb,
            Wiersze = dane.Wiersze,
            Utworzono = dane.Utworzono,
            Zaktualizowano = dane.Zaktualizowano,
            Pominieto = dane.Pominieto,
            Bledne = dane.Bledne,
            ZaimportowanoO = teraz,
            ZaimportowalId = uzytkownik,
        };
    }
}

public enum StatusZadaniaEksportu
{
    Oczekuje = 0,
    WToku = 1,
    Gotowy = 2,
    Blad = 3,
}

/// <summary>
/// Zlecenie asynchronicznego eksportu dużego zbioru (wykonuje job w tle, kontekst tenanta ustawiony per zlecenie). Wynik (plik) jest przechowywany
/// w tabeli do czasu wygaśnięcia (<see cref="WygasaO"/>) i usuwany przez sprzątanie.
/// </summary>
public sealed class ZadanieEksportu : AggregateRoot<ZadanieEksportuId>, ITenantOwned
{
    private ZadanieEksportu()
        : base(new ZadanieEksportuId(Guid.AllBitsSet))
    {
    }

    private ZadanieEksportu(ZadanieEksportuId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Encja { get; private set; } = string.Empty;

    public string Format { get; private set; } = string.Empty;

    /// <summary>Filtry i kolumny zlecenia jako JSON (kontrakt wersjonowany polem <c>v</c>).</summary>
    public string ZleceniaJson { get; private set; } = "{}";

    public StatusZadaniaEksportu Status { get; private set; }

    public string? Blad { get; private set; }

    public int? Wiersze { get; private set; }

    public long? Rozmiar { get; private set; }

    public string? NazwaPliku { get; private set; }

    public string? TypTresci { get; private set; }

    public byte[]? Tresc { get; private set; }

    public Guid? UtworzylId { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? ZakonczonoO { get; private set; }

    public DateTimeOffset? WygasaO { get; private set; }

    public static ZadanieEksportu Utworz(ZadanieEksportuId id, TenantId tenantId, string encja, string format, string zleceniaJson, Guid? uzytkownik, DateTimeOffset teraz) =>
        new(id) { TenantId = tenantId, Encja = encja, Format = format, ZleceniaJson = zleceniaJson, UtworzylId = uzytkownik, UtworzonoO = teraz, Status = StatusZadaniaEksportu.Oczekuje };

    public void RozpocznijWToku() => Status = StatusZadaniaEksportu.WToku;

    public void Zakoncz(string nazwaPliku, string typTresci, byte[] tresc, int wiersze, DateTimeOffset teraz, DateTimeOffset wygasa)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        Status = StatusZadaniaEksportu.Gotowy;
        NazwaPliku = nazwaPliku;
        TypTresci = typTresci;
        Tresc = tresc;
        Rozmiar = tresc.LongLength;
        Wiersze = wiersze;
        ZakonczonoO = teraz;
        WygasaO = wygasa;
        Blad = null;
    }

    public void Niepowodzenie(string kod, DateTimeOffset teraz, DateTimeOffset wygasa)
    {
        Status = StatusZadaniaEksportu.Blad;
        Blad = kod.Length <= 200 ? kod : kod[..200];
        ZakonczonoO = teraz;
        WygasaO = wygasa;
        Tresc = null;
    }
}
