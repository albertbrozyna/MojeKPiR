using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Firmy;

public readonly record struct DanePodatnikaId(Guid Value) : IStronglyTypedId;

[EventContract("firmy.dane-podatnika-changed", 1)]
public sealed record DanePodatnikaZmienione(Guid TenantId) : IDomainEvent;

/// <summary>Punkt osi czasu kodu urzędu skarbowego (append-only; ADR-071).</summary>
public sealed record KodUrzeduOd(DateOnly ObowiazujeOd, string Kod);

/// <summary>Jawne dane osobowe podatnika (nagłówek JPK: <c>OsobaFizyczna</c>) — w agregacie przechowywane wyłącznie jako szyfrogram.</summary>
public sealed record DaneOsobowePodatnika(string ImiePierwsze, string Nazwisko, DateOnly DataUrodzenia)
{
    public const int MaksymalnaDlugoscImienia = 30;
    public const int MaksymalnaDlugoscNazwiska = 81;

    /// <summary>Normalizuje (trim) i sprawdza ograniczenia schematu JPK (TImie 30, TNazwisko 81, TDataUrodzenia 1900–2050).</summary>
    public static Result<DaneOsobowePodatnika> Utworz(string? imiePierwsze, string? nazwisko, DateOnly? dataUrodzenia)
    {
        var bledy = new Dictionary<string, string[]>();
        var imie = imiePierwsze?.Trim();
        var nazw = nazwisko?.Trim();
        if (string.IsNullOrEmpty(imie) || imie.Length > MaksymalnaDlugoscImienia || imie.Any(char.IsControl))
        {
            bledy["imiePierwsze"] = [$"Imię jest wymagane (najwyżej {MaksymalnaDlugoscImienia} znaków)."];
        }

        if (string.IsNullOrEmpty(nazw) || nazw.Length > MaksymalnaDlugoscNazwiska || nazw.Any(char.IsControl))
        {
            bledy["nazwisko"] = [$"Nazwisko jest wymagane (najwyżej {MaksymalnaDlugoscNazwiska} znaków)."];
        }

        if (dataUrodzenia is not { Year: >= 1900 and <= 2050 })
        {
            bledy["dataUrodzenia"] = ["Data urodzenia jest wymagana (lata 1900–2050)."];
        }

        return bledy.Count > 0
            ? Error.Validation("firma.podatnik_dane", "Dane podatnika są niepoprawne.", bledy)
            : new DaneOsobowePodatnika(imie!, nazw!, dataUrodzenia!.Value);
    }

    /// <summary>Postać jawna do zaszyfrowania: <c>rrrr-mm-dd\nimię\nnazwisko</c> (imię i nazwisko bez znaków sterujących).</summary>
    public string DoZapisu() =>
        $"{DataUrodzenia.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}\n{ImiePierwsze}\n{Nazwisko}";

    public static DaneOsobowePodatnika ZZapisu(string jawne)
    {
        ArgumentNullException.ThrowIfNull(jawne);
        var czesci = jawne.Split('\n', 3);
        return new DaneOsobowePodatnika(czesci[1], czesci[2], DateOnly.ParseExact(czesci[0], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Dane podatnika do nagłówków deklaracji/JPK (1:1 z tenantem): dane osobowe jako szyfrogram (envelope encryption — szyfruje warstwa aplikacji)
/// i oś czasu kodu urzędu skarbowego (append-only; pierwszy wpis obowiązuje także wstecz — brak wcześniejszej wiedzy, ADR-071).
/// </summary>
public sealed partial class DanePodatnika : AggregateRoot<DanePodatnikaId>, ITenantOwned
{
    private List<KodUrzeduOd> _kodyUrzedu = [];

    private DanePodatnika()
        : base(new DanePodatnikaId(Guid.AllBitsSet))
    {
    }

    private DanePodatnika(DanePodatnikaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Szyfrogram (format <see cref="DaneOsobowePodatnika.DoZapisu"/>) z imieniem, nazwiskiem i datą urodzenia (<c>null</c> — nieuzupełnione).</summary>
    [Wrazliwe]
    public string? DaneOsoboweZaszyfrowane { get; private set; }

    public IReadOnlyList<KodUrzeduOd> KodyUrzedu => _kodyUrzedu.AsReadOnly();

    public DateTimeOffset ZmienionoO { get; private set; }

    public static DanePodatnika Utworz(DanePodatnikaId id, TenantId tenantId, DateTimeOffset teraz) =>
        new(id) { TenantId = tenantId, ZmienionoO = teraz };

    public static bool PoprawnyKodUrzedu(string? kod) => kod is not null && FormatKodu().IsMatch(kod);

    public void UstawDaneOsobowe(string szyfrogram, DateTimeOffset teraz)
    {
        DaneOsoboweZaszyfrowane = szyfrogram;
        ZmienionoO = teraz;
        Raise(new DanePodatnikaZmienione(TenantId.Value));
    }

    /// <summary>Re-szyfrowanie po rotacji klucza — bez zmiany treści i bez zdarzenia.</summary>
    public void PodmienSzyfrogram(string szyfrogram) => DaneOsoboweZaszyfrowane = szyfrogram;

    /// <summary>
    /// Zmiana kodu urzędu od dnia (append-only). Ten sam kod co ostatni — bez zmian; inny — data musi być późniejsza od ostatniego wpisu.
    /// </summary>
    public Result ZmienKodUrzedu(string? kod, DateOnly obowiazujeOd, DateTimeOffset teraz)
    {
        var k = kod?.Trim();
        if (!PoprawnyKodUrzedu(k))
        {
            return Error.Validation("firma.podatnik_kod_urzedu", "Kod urzędu skarbowego: cztery cyfry.");
        }

        var ostatni = _kodyUrzedu.Count == 0 ? null : _kodyUrzedu[^1];
        if (ostatni?.Kod == k)
        {
            return Result.Success();
        }

        if (ostatni is not null && obowiazujeOd <= ostatni.ObowiazujeOd)
        {
            return Error.Conflict("firma.podatnik_kod_chronologia", "Data zmiany kodu urzędu musi być późniejsza niż ostatnia zmiana.")
                .WithArgs(("od", ostatni.ObowiazujeOd.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        }

        _kodyUrzedu = [.. _kodyUrzedu, new KodUrzeduOd(obowiazujeOd, k!)];
        ZmienionoO = teraz;
        Raise(new DanePodatnikaZmienione(TenantId.Value));
        return Result.Success();
    }

    /// <summary>Kod obowiązujący w dniu: ostatni z <c>ObowiazujeOd ≤ dzień</c>; przed pierwszym wpisem — pierwszy wpis.</summary>
    public string? KodUrzeduNaDzien(DateOnly dzien) =>
        _kodyUrzedu.LastOrDefault(k => k.ObowiazujeOd <= dzien)?.Kod ?? _kodyUrzedu.FirstOrDefault()?.Kod;

    [GeneratedRegex("^[0-9]{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex FormatKodu();
}
