using System.Globalization;
using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Jpk;

public readonly record struct PlikJpkId(Guid Value) : IStronglyTypedId;

[EventContract("jpk.file_generated", 1)]
public sealed record PlikJpkWygenerowany(Guid TenantId, Guid PlikId, string Rodzaj, DateOnly DataOd, DateOnly DataDo) : IDomainEvent;

[EventContract("jpk.file_approved", 1)]
public sealed record PlikJpkZatwierdzony(Guid TenantId, Guid PlikId, string Rodzaj) : IDomainEvent;

[EventContract("jpk.file_sent", 1)]
public sealed record PlikJpkWyslany(Guid TenantId, Guid PlikId, string Rodzaj, DateOnly DataOd, DateOnly DataDo, string NumerReferencyjny) : IDomainEvent;

/// <summary>Cykl życia pliku: Wygenerowany → Zatwierdzony → Wysłany; plik niewysłany zastępuje nowsza wersja za ten sam okres i cel (Zastąpiony).</summary>
public enum StatusPlikuJpk
{
    Wygenerowany = 1,
    Zatwierdzony = 2,
    Wyslany = 3,
    Zastapiony = 4,
}

/// <summary>Cel złożenia JPK_PKPIR (schemat, element CelZlozenia): 0 — na żądanie, 1 — pierwsze złożenie obligatoryjnego JPK, 2 — korekta.</summary>
public static class CelZlozeniaJpk
{
    public const byte NaZadanie = 0;
    public const byte Zlozenie = 1;
    public const byte Korekta = 2;

    public static bool Poprawny(byte cel) => cel is NaZadanie or Zlozenie or Korekta;
}

/// <summary>Dane tworzące plik JPK — wynik generatora (<c>IJpkGenerator</c>) zweryfikowany względem schematu XSD.</summary>
public sealed record DanePlikuJpk(
    string Rodzaj,
    string KodSystemowy,
    byte CelZlozenia,
    DateOnly DataOd,
    DateOnly DataDo,
    string Tresc,
    string Sha256,
    int LiczbaWierszy,
    decimal SumaPrzychodow,
    IReadOnlyList<string> Ostrzezenia);

/// <summary>
/// Plik JPK wspólny dla rodzin JPK (PKPIR, później V7, ST, EWP). Treść pliku, jej skrót SHA-256 i okres są niezmienne od utworzenia
/// (niezmiennik egzekwowany także triggerem w bazie); zmienia się wyłącznie status — zatwierdzenie i ręczne oznaczenie wysłania (tryb awaryjny
/// wobec bramki MF, etap 07d). Korekta to nowy plik z celem „korekta”.
/// </summary>
public sealed partial class PlikJpk : AggregateRoot<PlikJpkId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNumeruReferencyjnego = 64;

    private List<string> _ostrzezenia = [];

    private PlikJpk()
        : base(new PlikJpkId(Guid.AllBitsSet))
    {
    }

    private PlikJpk(PlikJpkId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Rodzina JPK (np. <c>PKPIR</c>).</summary>
    public string Rodzaj { get; private set; } = string.Empty;

    /// <summary>Kod systemowy schematu (np. <c>JPK_PKPIR (3)</c>).</summary>
    public string KodSystemowy { get; private set; } = string.Empty;

    public byte CelZlozenia { get; private set; }

    public DateOnly DataOd { get; private set; }

    public DateOnly DataDo { get; private set; }

    public int Rok { get; private set; }

    public StatusPlikuJpk Status { get; private set; }

    /// <summary>Treść pliku XML (UTF-8).</summary>
    public string Tresc { get; private set; } = string.Empty;

    /// <summary>SHA-256 treści w UTF-8 (hex, małe litery).</summary>
    public string Sha256 { get; private set; } = string.Empty;

    public int RozmiarBajtow { get; private set; }

    public int LiczbaWierszy { get; private set; }

    public decimal SumaPrzychodow { get; private set; }

    public IReadOnlyList<string> Ostrzezenia => _ostrzezenia;

    public DateTimeOffset WygenerowanoO { get; private set; }

    public DateTimeOffset? ZatwierdzonoO { get; private set; }

    public DateTimeOffset? WyslanoO { get; private set; }

    /// <summary>Data wysłania podana przez użytkownika (plik mógł zostać wysłany innym kanałem).</summary>
    public DateOnly? DataWyslania { get; private set; }

    /// <summary>Numer referencyjny / identyfikator wysyłki nadany przez system MF, wpisany przez użytkownika.</summary>
    public string? NumerReferencyjny { get; private set; }

    public DateTimeOffset? ZastapionoO { get; private set; }

    public static Result<PlikJpk> Utworz(PlikJpkId id, TenantId tenantId, DanePlikuJpk dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        if (string.IsNullOrWhiteSpace(dane.Rodzaj) || string.IsNullOrWhiteSpace(dane.KodSystemowy) || string.IsNullOrEmpty(dane.Tresc)
            || !CelZlozeniaJpk.Poprawny(dane.CelZlozenia) || dane.DataOd > dane.DataDo || dane.DataOd.Year != dane.DataDo.Year
            || dane.LiczbaWierszy < 0 || dane.Sha256 is null || !Sha256Regex().IsMatch(dane.Sha256))
        {
            return Error.Validation("jpk.plik_niepoprawny", "Dane pliku JPK są niepoprawne.");
        }

        var plik = new PlikJpk(id)
        {
            TenantId = tenantId,
            Rodzaj = dane.Rodzaj,
            KodSystemowy = dane.KodSystemowy,
            CelZlozenia = dane.CelZlozenia,
            DataOd = dane.DataOd,
            DataDo = dane.DataDo,
            Rok = dane.DataOd.Year,
            Status = StatusPlikuJpk.Wygenerowany,
            Tresc = dane.Tresc,
            Sha256 = dane.Sha256,
            RozmiarBajtow = System.Text.Encoding.UTF8.GetByteCount(dane.Tresc),
            LiczbaWierszy = dane.LiczbaWierszy,
            SumaPrzychodow = dane.SumaPrzychodow,
            WygenerowanoO = teraz,
            _ostrzezenia = [.. dane.Ostrzezenia],
        };
        plik.Raise(new PlikJpkWygenerowany(tenantId.Value, id.Value, dane.Rodzaj, dane.DataOd, dane.DataDo));
        return plik;
    }

    public Result Zatwierdz(DateTimeOffset teraz)
    {
        if (Status != StatusPlikuJpk.Wygenerowany)
        {
            return Error.BusinessRule("jpk.plik_nie_wygenerowany", "Zatwierdzić można tylko świeżo wygenerowany plik.");
        }

        Status = StatusPlikuJpk.Zatwierdzony;
        ZatwierdzonoO = teraz;
        Raise(new PlikJpkZatwierdzony(TenantId.Value, Id.Value, Rodzaj));
        return Result.Success();
    }

    /// <summary>Ręczne oznaczenie wysłania (tryb awaryjny): tylko zatwierdzony plik, numer referencyjny wymagany, data nie z przyszłości i nie przed wygenerowaniem pliku.</summary>
    public Result OznaczJakoWyslany(string? numerReferencyjny, DateOnly dataWyslania, DateOnly dzis, DateTimeOffset teraz)
    {
        if (Status != StatusPlikuJpk.Zatwierdzony)
        {
            return Error.BusinessRule("jpk.plik_nie_zatwierdzony", "Wysłany można oznaczyć tylko zatwierdzony plik.");
        }

        var numer = numerReferencyjny?.Trim();
        if (string.IsNullOrEmpty(numer) || numer.Length > MaksymalnaDlugoscNumeruReferencyjnego || numer.Any(char.IsControl))
        {
            return Error.Validation(
                "jpk.numer_referencyjny", "Numer referencyjny jest wymagany.",
                new Dictionary<string, string[]> { ["numerReferencyjny"] = [$"Podaj numer referencyjny (1–{MaksymalnaDlugoscNumeruReferencyjnego} znaków)."] });
        }

        if (dataWyslania > dzis || dataWyslania < DateOnly.FromDateTime(WygenerowanoO.UtcDateTime).AddDays(-1))
        {
            return Error.Validation(
                "jpk.data_wyslania", "Data wysłania jest niepoprawna.",
                new Dictionary<string, string[]> { ["dataWyslania"] = ["Data nie może być z przyszłości ani sprzed wygenerowania pliku."] });
        }

        Status = StatusPlikuJpk.Wyslany;
        NumerReferencyjny = numer;
        DataWyslania = dataWyslania;
        WyslanoO = teraz;
        Raise(new PlikJpkWyslany(TenantId.Value, Id.Value, Rodzaj, DataOd, DataDo, numer));
        return Result.Success();
    }

    /// <summary>Plik niewysłany zastępuje nowsza wersja za ten sam okres i cel; wysłanego nie zastępuje się (korekta to osobny plik z celem „korekta”).</summary>
    public Result Zastap(DateTimeOffset teraz)
    {
        if (Status is not (StatusPlikuJpk.Wygenerowany or StatusPlikuJpk.Zatwierdzony))
        {
            return Error.BusinessRule("jpk.plik_nie_do_zastapienia", "Zastąpić można tylko plik, który nie został wysłany.");
        }

        Status = StatusPlikuJpk.Zastapiony;
        ZastapionoO = teraz;
        return Result.Success();
    }

    /// <summary>Skrót SHA-256 (hex, małe litery) treści w UTF-8 — jedyny sposób liczenia skrótu pliku w systemie.</summary>
    public static string PoliczSha256(string tresc)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tresc))).ToLower(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Regex();
}
