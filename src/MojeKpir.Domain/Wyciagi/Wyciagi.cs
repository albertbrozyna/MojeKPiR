using System.Globalization;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Wyciagi;

public readonly record struct ImportWyciaguId(Guid Value) : IStronglyTypedId;

public readonly record struct TransakcjaBankowaId(Guid Value) : IStronglyTypedId;

public readonly record struct ProfilCsvId(Guid Value) : IStronglyTypedId;

[EventContract("wyciagi.import-committed", 1)]
public sealed record ImportWyciaguZatwierdzony(Guid TenantId, Guid ImportId, Guid RachunekFirmyId, int LiczbaTransakcji) : IDomainEvent;

[EventContract("wyciagi.import-withdrawn", 1)]
public sealed record ImportWyciaguWycofany(Guid TenantId, Guid ImportId) : IDomainEvent;

/// <summary>Limity i reguły pól importu wyciągów.</summary>
public static class ReguliWyciagow
{
    public const int MaksNazwaProfilu = 80;
    public const int MaksNazwaPliku = 200;
    public const int MaksKontrahent = 200;
    public const int MaksTytul = 1000;
    public const int MaksReferencja = 100;
    public const int MaksParser = 40;
    public const int MaksKolumna = 80;
    public const int MaksKolumnTytulu = 6;
    public const int MaksPowod = 300;

    public static readonly IReadOnlyList<char> DozwoloneSeparatory = [';', ',', '\t', '|'];

    public static readonly IReadOnlyList<string> DozwoloneKodowania = ["utf-8", "windows-1250", "iso-8859-2"];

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
/// Mapowanie kolumn pliku CSV (profil banku jako dane, bez kodu). Kolumna to nazwa z nagłówka (bez rozróżniania wielkości liter)
/// albo <c>#N</c> (numer kolumny od 1) — to drugie jest wymagane, gdy plik nie ma nagłówka.
/// </summary>
public sealed record MapowanieCsv
{
    public char Separator { get; init; } = ';';

    public string Kodowanie { get; init; } = "utf-8";

    /// <summary>Liczba wierszy do pominięcia przed nagłówkiem (np. metadane banku).</summary>
    public int PominWierszy { get; init; }

    public bool MaNaglowek { get; init; } = true;

    /// <summary>Wzorzec daty (<c>yyyy-MM-dd</c>, <c>dd.MM.yyyy</c>, <c>dd-MM-yyyy</c>, <c>yyyyMMdd</c>, <c>dd/MM/yyyy</c>).</summary>
    public string FormatDaty { get; init; } = "yyyy-MM-dd";

    /// <summary>Separator dziesiętny kwot: <c>,</c> lub <c>.</c> (drugi znak jest traktowany jako separator tysięcy).</summary>
    public char SeparatorDziesietny { get; init; } = ',';

    public string KolumnaDataKsiegowania { get; init; } = string.Empty;

    public string? KolumnaDataOperacji { get; init; }

    /// <summary>Kwota ze znakiem (jedna kolumna) albo para <see cref="KolumnaObciazenia"/> + <see cref="KolumnaUznania"/>.</summary>
    public string? KolumnaKwota { get; init; }

    public string? KolumnaObciazenia { get; init; }

    public string? KolumnaUznania { get; init; }

    /// <summary>Brak kolumny waluty = waluta rachunku firmy.</summary>
    public string? KolumnaWaluta { get; init; }

    public string? KolumnaKontrahent { get; init; }

    public string? KolumnaIban { get; init; }

    /// <summary>Kolumny składane (spacją) w tytuł operacji.</summary>
    public IReadOnlyList<string> KolumnyTytulu { get; init; } = [];

    public string? KolumnaReferencja { get; init; }

    public string? KolumnaSaldo { get; init; }

    public Result Waliduj()
    {
        if (!ReguliWyciagow.DozwoloneSeparatory.Contains(Separator))
        {
            return Error.Validation("wyciagi.profil.separator", "Separator: ; , tabulator lub |.");
        }

        if (!ReguliWyciagow.DozwoloneKodowania.Contains(Kodowanie, StringComparer.OrdinalIgnoreCase))
        {
            return Error.Validation("wyciagi.profil.kodowanie", $"Kodowanie: {string.Join(", ", ReguliWyciagow.DozwoloneKodowania)}.");
        }

        if (PominWierszy is < 0 or > 100)
        {
            return Error.Validation("wyciagi.profil.pomin", "Liczba pomijanych wierszy: 0–100.");
        }

        if (SeparatorDziesietny is not (',' or '.'))
        {
            return Error.Validation("wyciagi.profil.dziesietny", "Separator dziesiętny: , lub .");
        }

        if (!PoprawnyFormatDaty(FormatDaty))
        {
            return Error.Validation("wyciagi.profil.format_daty", "Format daty musi zawierać yyyy, MM i dd oraz tylko znaki yMd - . / (np. dd.MM.yyyy).");
        }

        var wszystkie = Kolumny().ToList();
        if (string.IsNullOrWhiteSpace(KolumnaDataKsiegowania))
        {
            return Error.Validation("wyciagi.profil.data", "Kolumna daty księgowania jest wymagana.");
        }

        var kwotaJedna = !string.IsNullOrWhiteSpace(KolumnaKwota);
        var kwotaPara = !string.IsNullOrWhiteSpace(KolumnaObciazenia) && !string.IsNullOrWhiteSpace(KolumnaUznania);
        if (kwotaJedna == kwotaPara)
        {
            return Error.Validation("wyciagi.profil.kwota", "Podaj albo kolumnę kwoty (ze znakiem), albo parę kolumn obciążeń i uznań.");
        }

        if (KolumnyTytulu.Count > ReguliWyciagow.MaksKolumnTytulu)
        {
            return Error.Validation("wyciagi.profil.tytul", $"Najwyżej {ReguliWyciagow.MaksKolumnTytulu} kolumn tytułu.");
        }

        foreach (var k in wszystkie)
        {
            if (k.Length > ReguliWyciagow.MaksKolumna)
            {
                return Error.Validation("wyciagi.profil.kolumna", $"Nazwa kolumny: do {ReguliWyciagow.MaksKolumna} znaków.");
            }

            if (!MaNaglowek && !PoprawnyNumerKolumny(k))
            {
                return Error.Validation("wyciagi.profil.kolumna", "Plik bez nagłówka: kolumny wskazuj numerem (#1, #2, …).");
            }

            if (k.StartsWith('#') && !PoprawnyNumerKolumny(k))
            {
                return Error.Validation("wyciagi.profil.kolumna", $"Niepoprawny numer kolumny „{k}” (oczekiwano #N, N ≥ 1).");
            }
        }

        return Result.Success();
    }

    public IEnumerable<string> Kolumny()
    {
        var wszystkie = new[]
        {
            KolumnaDataKsiegowania, KolumnaDataOperacji, KolumnaKwota, KolumnaObciazenia, KolumnaUznania, KolumnaWaluta, KolumnaKontrahent, KolumnaIban, KolumnaReferencja, KolumnaSaldo,
        };
        return wszystkie.Concat(KolumnyTytulu).Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k!.Trim());
    }

    public static bool PoprawnyNumerKolumny(string k) =>
        k.Length is > 1 and <= 4 && k[0] == '#' && int.TryParse(k.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1;

    private static bool PoprawnyFormatDaty(string f) =>
        !string.IsNullOrWhiteSpace(f) && f.Length <= 20 && f.All(c => c is 'y' or 'M' or 'd' or '-' or '.' or '/')
        && f.Contains("yyyy", StringComparison.Ordinal) && f.Contains("MM", StringComparison.Ordinal) && f.Contains("dd", StringComparison.Ordinal);
}

/// <summary>Profil mapowania CSV banku zapisany przez firmę (dane, nie kod).</summary>
public sealed class ProfilCsv : AggregateRoot<ProfilCsvId>, ITenantOwned
{
    private ProfilCsv()
        : base(new ProfilCsvId(Guid.AllBitsSet))
    {
    }

    private ProfilCsv(ProfilCsvId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    public MapowanieCsv Mapowanie { get; private set; } = new();

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<ProfilCsv> Utworz(ProfilCsvId id, TenantId tenantId, string nazwa, MapowanieCsv mapowanie, DateTimeOffset teraz)
    {
        var p = new ProfilCsv(id) { TenantId = tenantId, UtworzonoO = teraz };
        var wynik = p.Zmien(nazwa, mapowanie);
        return wynik.IsFailure ? wynik.Error : p;
    }

    public Result Zmien(string nazwa, MapowanieCsv mapowanie)
    {
        ArgumentNullException.ThrowIfNull(mapowanie);
        if (string.IsNullOrWhiteSpace(nazwa) || nazwa.Trim().Length > ReguliWyciagow.MaksNazwaProfilu)
        {
            return Error.Validation("wyciagi.profil.nazwa", $"Nazwa profilu: 1–{ReguliWyciagow.MaksNazwaProfilu} znaków.");
        }

        var wynik = mapowanie.Waliduj();
        if (wynik.IsFailure)
        {
            return wynik;
        }

        Nazwa = nazwa.Trim();
        Mapowanie = mapowanie;
        return Result.Success();
    }
}

/// <summary>Dane zatwierdzonego importu (wynik analizy wyciągu).</summary>
public sealed record DaneImportuWyciagu(
    string Parser, string NazwaPliku, string Sha256, string Waluta, DateOnly OkresOd, DateOnly OkresDo, decimal? SaldoPoczatkowe, decimal? SaldoKoncowe,
    int LiczbaTransakcji, int LiczbaPominietychDuplikatow, bool OstrzezeniaPotwierdzone);

/// <summary>
/// Zatwierdzony import wyciągu bankowego dla rachunku firmy: pochodzenie (parser, suma kontrolna pliku, plik źródłowy jako załącznik),
/// okres, salda i liczniki. Transakcje są osobnymi wierszami (<see cref="TransakcjaBankowa"/>).
/// </summary>
public sealed class ImportWyciagu : AggregateRoot<ImportWyciaguId>, ITenantOwned
{
    private ImportWyciagu()
        : base(new ImportWyciaguId(Guid.AllBitsSet))
    {
    }

    private ImportWyciagu(ImportWyciaguId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RachunekFirmyId RachunekFirmyId { get; private set; }

    public string Parser { get; private set; } = string.Empty;

    public string NazwaPliku { get; private set; } = string.Empty;

    /// <summary>SHA-256 pliku źródłowego (deduplikacja: ten sam plik na ten sam rachunek jest przyjęty raz).</summary>
    public string Sha256 { get; private set; } = string.Empty;

    /// <summary>Plik źródłowy zapisany jako załącznik (moduł załączników); <c>null</c>, gdy typ treści nie jest dozwolony w załącznikach.</summary>
    public Guid? ZalacznikId { get; private set; }

    public string Waluta { get; private set; } = "PLN";

    public DateOnly OkresOd { get; private set; }

    public DateOnly OkresDo { get; private set; }

    public decimal? SaldoPoczatkowe { get; private set; }

    public decimal? SaldoKoncowe { get; private set; }

    public int LiczbaTransakcji { get; private set; }

    public int LiczbaPominietychDuplikatow { get; private set; }

    public bool OstrzezeniaPotwierdzone { get; private set; }

    public DateTimeOffset ZaimportowanoO { get; private set; }

    public Guid? ZaimportowalId { get; private set; }

    public static Result<ImportWyciagu> Utworz(
        ImportWyciaguId id, TenantId tenantId, RachunekFirmyId rachunekId, DaneImportuWyciagu dane, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        if (dane.LiczbaTransakcji < 0 || dane.OkresDo < dane.OkresOd)
        {
            return Error.Validation("wyciagi.import", "Niepoprawny okres lub liczba transakcji importu.");
        }

        var import = new ImportWyciagu(id)
        {
            TenantId = tenantId,
            RachunekFirmyId = rachunekId,
            Parser = dane.Parser,
            NazwaPliku = ReguliWyciagow.Przytnij(dane.NazwaPliku, ReguliWyciagow.MaksNazwaPliku) ?? "wyciag",
            Sha256 = dane.Sha256,
            Waluta = dane.Waluta,
            OkresOd = dane.OkresOd,
            OkresDo = dane.OkresDo,
            SaldoPoczatkowe = dane.SaldoPoczatkowe,
            SaldoKoncowe = dane.SaldoKoncowe,
            LiczbaTransakcji = dane.LiczbaTransakcji,
            LiczbaPominietychDuplikatow = dane.LiczbaPominietychDuplikatow,
            OstrzezeniaPotwierdzone = dane.OstrzezeniaPotwierdzone,
            ZaimportowanoO = teraz,
            ZaimportowalId = uzytkownik,
        };
        import.Raise(new ImportWyciaguZatwierdzony(tenantId.Value, id.Value, rachunekId.Value, dane.LiczbaTransakcji));
        return import;
    }

    public void PrzypiszZalacznik(Guid zalacznikId) => ZalacznikId = zalacznikId;

    public void OznaczWycofany() => Raise(new ImportWyciaguWycofany(TenantId.Value, Id.Value));
}

/// <summary>Dane jednej transakcji bankowej gotowe do zapisu (IBAN kontrahenta już zaszyfrowany przez warstwę aplikacji).</summary>
public sealed record DaneTransakcjiBankowej(
    DateOnly DataKsiegowania, DateOnly? DataOperacji, decimal Kwota, string Waluta, string? KontrahentNazwa, string? KontrahentIbanZaszyfrowany, string? KontrahentIbanIndeks,
    string? KontrahentIbanMaskowany, string? Tytul, string? Referencja, decimal? SaldoPo, string Hash, int Lp);

/// <summary>
/// Pojedyncza transakcja z wyciągu: data księgowania, kwota ze znakiem (uznanie dodatnie, obciążenie ujemne) z walutą,
/// kontrahent (nazwa; IBAN tylko zaszyfrowany + indeks ślepy), tytuł, referencja banku i hash deduplikacji.
/// </summary>
public sealed class TransakcjaBankowa : AggregateRoot<TransakcjaBankowaId>, ITenantOwned
{
    private TransakcjaBankowa()
        : base(new TransakcjaBankowaId(Guid.AllBitsSet))
    {
    }

    private TransakcjaBankowa(TransakcjaBankowaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public ImportWyciaguId ImportId { get; private set; }

    public RachunekFirmyId RachunekFirmyId { get; private set; }

    /// <summary>Numer kolejny w pliku źródłowym (1…).</summary>
    public int Lp { get; private set; }

    public DateOnly DataKsiegowania { get; private set; }

    public DateOnly? DataOperacji { get; private set; }

    /// <summary>Kwota ze znakiem (uznanie &gt; 0, obciążenie &lt; 0).</summary>
    public decimal Kwota { get; private set; }

    public string Waluta { get; private set; } = "PLN";

    public string? KontrahentNazwa { get; private set; }

    [Wrazliwe]
    public string? KontrahentIbanZaszyfrowany { get; private set; }

    public string? KontrahentIbanIndeks { get; private set; }

    public string? KontrahentIbanMaskowany { get; private set; }

    public string? Tytul { get; private set; }

    public string? Referencja { get; private set; }

    /// <summary>Saldo rachunku po operacji (z pliku albo wyliczone z sald wyciągu); <c>null</c>, gdy nieznane.</summary>
    public decimal? SaldoPo { get; private set; }

    public string Hash { get; private set; } = string.Empty;

    /// <summary>Stan parowania z zapisami w systemie (ADR-092).</summary>
    public StanTransakcji Stan { get; private set; } = StanTransakcji.Nowa;

    /// <summary>Dlaczego transakcji nie trzeba parować (np. opłata bankowa, przelew własny).</summary>
    public string? PowodPominiecia { get; private set; }

    public static Result<TransakcjaBankowa> Utworz(TransakcjaBankowaId id, TenantId tenantId, ImportWyciaguId importId, RachunekFirmyId rachunekId, DaneTransakcjiBankowej d)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.Kwota == 0m)
        {
            return Error.Validation("wyciagi.transakcja.kwota", "Kwota transakcji nie może być zerowa.");
        }

        if (d.Hash.Length != 64)
        {
            return Error.Validation("wyciagi.transakcja.hash", "Niepoprawny hash transakcji.");
        }

        return new TransakcjaBankowa(id)
        {
            TenantId = tenantId,
            ImportId = importId,
            RachunekFirmyId = rachunekId,
            Lp = d.Lp,
            DataKsiegowania = d.DataKsiegowania,
            DataOperacji = d.DataOperacji,
            Kwota = d.Kwota,
            Waluta = d.Waluta,
            KontrahentNazwa = ReguliWyciagow.Przytnij(d.KontrahentNazwa, ReguliWyciagow.MaksKontrahent),
            KontrahentIbanZaszyfrowany = d.KontrahentIbanZaszyfrowany,
            KontrahentIbanIndeks = d.KontrahentIbanIndeks,
            KontrahentIbanMaskowany = d.KontrahentIbanMaskowany,
            Tytul = ReguliWyciagow.Przytnij(d.Tytul, ReguliWyciagow.MaksTytul),
            Referencja = ReguliWyciagow.Przytnij(d.Referencja, ReguliWyciagow.MaksReferencja),
            SaldoPo = d.SaldoPo,
            Hash = d.Hash,
        };
    }

    public void PodmienIban(string zaszyfrowany) => KontrahentIbanZaszyfrowany = zaszyfrowany;

    /// <summary>Parować można nową transakcję i taką, którą wcześniej pominięto.</summary>
    public Result Dopasuj(string cel)
    {
        if (Stan == StanTransakcji.Dopasowana)
        {
            return BledyParowania.JuzDopasowana;
        }

        Stan = StanTransakcji.Dopasowana;
        PowodPominiecia = null;
        Raise(new TransakcjaDopasowana(TenantId.Value, Id.Value, cel));
        return Result.Success();
    }

    public Result Pomin(string powod)
    {
        if (Stan == StanTransakcji.Dopasowana)
        {
            return BledyParowania.JuzDopasowana;
        }

        if (string.IsNullOrWhiteSpace(powod) || powod.Trim().Length > ReguliWyciagow.MaksPowod)
        {
            return Error.Validation(
                "wyciagi.powod", "Podaj powód pominięcia.", new Dictionary<string, string[]> { ["powod"] = [$"Powód jest wymagany (do {ReguliWyciagow.MaksPowod} znaków)."] });
        }

        Stan = StanTransakcji.Zignorowana;
        PowodPominiecia = powod.Trim();
        return Result.Success();
    }

    /// <summary>Transakcja znowu czeka na parowanie.</summary>
    public Result Zwolnij()
    {
        if (Stan == StanTransakcji.Nowa)
        {
            return BledyParowania.Niedopasowana;
        }

        Stan = StanTransakcji.Nowa;
        PowodPominiecia = null;
        Raise(new TransakcjaZwolniona(TenantId.Value, Id.Value));
        return Result.Success();
    }
}
