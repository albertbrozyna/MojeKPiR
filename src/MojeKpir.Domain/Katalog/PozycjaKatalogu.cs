using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Katalog;

public readonly record struct PozycjaKataloguId(Guid Value) : IStronglyTypedId;

[EventContract("katalog.created", 1)]
public sealed record PozycjaKataloguUtworzona(Guid TenantId, Guid PozycjaId) : IDomainEvent;

[EventContract("katalog.changed", 1)]
public sealed record PozycjaKataloguZmieniona(Guid TenantId, Guid PozycjaId) : IDomainEvent;

[EventContract("katalog.archived", 1)]
public sealed record PozycjaKataloguZarchiwizowana(Guid TenantId, Guid PozycjaId) : IDomainEvent;

public enum RodzajPozycji
{
    Towar = 1,
    Usluga = 2,
}

/// <summary>
/// Dane pozycji katalogu. <paramref name="StawkaVat"/> to klucz stawki z danych reguł (<c>vat.stawki</c>) — domena sprawdza tylko kształt,
/// przynależność do reguł sprawdza handler; domena nie zna żadnej konkretnej stawki.
/// </summary>
public sealed record DanePozycjiKatalogu(
    string? Kod, string? Nazwa, RodzajPozycji Rodzaj, string? Jednostka, decimal CenaNetto, string? Waluta, string? StawkaVat,
    string? Pkwiu, string? Cn, string? Opis, string? StawkaRyczaltu = null, string? KodGtu = null);

/// <summary>Pozycja katalogu towarów i usług. Archiwizacja zamiast usunięcia (pozycje trafiają do dokumentów); kod (SKU) unikalny w tenancie, także wśród zarchiwizowanych.</summary>
public sealed class PozycjaKatalogu : AggregateRoot<PozycjaKataloguId>, ITenantOwned
{
    public const int MaksymalnaDlugoscKodu = 40;
    public const int MaksymalnaDlugoscNazwy = 200;
    public const int MaksymalnaDlugoscOpisu = 2000;
    public const int MaksymalnaDlugoscJednostki = 20;
    public const int MaksymalnaDlugoscStawki = 10;
    public const int MaksymalnaDlugoscKoduGtu = 16;
    public const int MaksymalneMiejscaCeny = 4;
    public const decimal MaksymalnaCena = 999_999_999m;

    private static readonly Regex FormatKodu = new(@"^[A-Z0-9][A-Z0-9._/\-]*$", RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex FormatKluczaSlownika = new(@"^[a-z0-9_.]+$", RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex FormatKoduGtu = new(@"^[A-Z0-9_]+$", RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex FormatPkwiu = new(@"^[0-9.]{2,16}$", RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));
    private static readonly Regex FormatCn = new(@"^[0-9]{4,10}$", RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    private PozycjaKatalogu()
        : base(new PozycjaKataloguId(Guid.AllBitsSet))
    {
    }

    private PozycjaKatalogu(PozycjaKataloguId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Kod (SKU), wielkie litery; unikalny w tenancie bez względu na wielkość liter.</summary>
    public string Kod { get; private set; } = string.Empty;

    public string Nazwa { get; private set; } = string.Empty;

    public RodzajPozycji Rodzaj { get; private set; }

    /// <summary>Klucz jednostki ze słownika jednostek (rejestr rozszerzalny, nie reguła podatkowa).</summary>
    public string Jednostka { get; private set; } = string.Empty;

    public decimal CenaNetto { get; private set; }

    public string Waluta { get; private set; } = "PLN";

    /// <summary>Klucz stawki VAT z reguł <c>vat.stawki</c> (np. „23”, „zw”) lub <c>null</c>; wartość dobiera/weryfikuje reguła na dzień dokumentu, nie ta pozycja.</summary>
    public string? StawkaVat { get; private set; }

    public string? Pkwiu { get; private set; }

    public string? Cn { get; private set; }

    public string? Opis { get; private set; }

    /// <summary>Kod stawki ryczałtu z reguły <c>pit.ryczalt</c>, podpowiadany na pozycji faktury; <c>null</c> — domyślna firmy.</summary>
    public string? StawkaRyczaltu { get; private set; }

    /// <summary>Kod GTU ze słownika reguły <c>vat.jpk_v7</c>, wpisywany domyślnie w ewidencji VAT po wystawieniu faktury z tą pozycją.</summary>
    public string? KodGtu { get; private set; }

    public bool Zarchiwizowana { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<PozycjaKatalogu> Utworz(PozycjaKataloguId id, TenantId tenantId, DanePozycjiKatalogu dane, DateTimeOffset teraz)
    {
        var pozycja = new PozycjaKatalogu(id) { TenantId = tenantId, UtworzonoO = teraz };
        var wynik = pozycja.Ustaw(dane);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        pozycja.Raise(new PozycjaKataloguUtworzona(tenantId.Value, id.Value));
        return pozycja;
    }

    public static readonly Error JestZarchiwizowana = Error.BusinessRule("katalog.zarchiwizowana", "Pozycja jest zarchiwizowana — najpierw ją przywróć.");

    public Result Zmien(DanePozycjiKatalogu dane)
    {
        if (Zarchiwizowana)
        {
            return JestZarchiwizowana;
        }

        var wynik = Ustaw(dane);
        if (wynik.IsSuccess)
        {
            Raise(new PozycjaKataloguZmieniona(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    public Result Archiwizuj()
    {
        if (Zarchiwizowana)
        {
            return Error.BusinessRule("katalog.zarchiwizowana", "Pozycja jest już zarchiwizowana.");
        }

        Zarchiwizowana = true;
        Raise(new PozycjaKataloguZarchiwizowana(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public Result Przywroc()
    {
        if (!Zarchiwizowana)
        {
            return Error.BusinessRule("katalog.aktywna", "Pozycja nie jest zarchiwizowana.");
        }

        Zarchiwizowana = false;
        Raise(new PozycjaKataloguZmieniona(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Normalizacja kodu używana też przy wyszukiwaniu (trim + wielkie litery niezależnie od kultury).</summary>
    public static string NormalizujKod(string? kod) => (kod ?? string.Empty).Trim().ToUpperInvariant();

    private Result Ustaw(DanePozycjiKatalogu d)
    {
        var bledy = new Dictionary<string, string[]>();
        var kod = NormalizujKod(d.Kod);
        if (kod.Length is 0 or > MaksymalnaDlugoscKodu || !FormatKodu.IsMatch(kod))
        {
            bledy["kod"] = [$"Kod (SKU) jest wymagany: litery, cyfry oraz . _ / - (najwyżej {MaksymalnaDlugoscKodu} znaków)."];
        }

        var nazwa = d.Nazwa?.Trim();
        if (string.IsNullOrEmpty(nazwa) || nazwa.Length > MaksymalnaDlugoscNazwy)
        {
            bledy["nazwa"] = [$"Nazwa jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków."];
        }

        if (!Enum.IsDefined(d.Rodzaj))
        {
            bledy["rodzaj"] = ["Nieznany rodzaj pozycji (towar lub usługa)."];
        }

        var jednostka = d.Jednostka?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(jednostka) || jednostka.Length > MaksymalnaDlugoscJednostki || !FormatKluczaSlownika.IsMatch(jednostka))
        {
            bledy["jednostka"] = ["Jednostka jest wymagana (klucz ze słownika jednostek)."];
        }

        if (d.CenaNetto < 0 || d.CenaNetto > MaksymalnaCena)
        {
            bledy["cenaNetto"] = [$"Cena netto: 0–{MaksymalnaCena:0}."];
        }
        else if (decimal.Round(d.CenaNetto, MaksymalneMiejscaCeny) != d.CenaNetto)
        {
            bledy["cenaNetto"] = [$"Cena netto ma najwyżej {MaksymalneMiejscaCeny} miejsca po przecinku."];
        }

        var waluta = SharedKernel.Money.Waluta.Create(d.Waluta ?? "PLN");
        if (waluta.IsFailure)
        {
            bledy["waluta"] = [waluta.Error.Message];
        }

        var stawka = string.IsNullOrWhiteSpace(d.StawkaVat) ? null : d.StawkaVat.Trim().ToLowerInvariant();
        if (stawka is not null && (stawka.Length > MaksymalnaDlugoscStawki || !FormatKluczaSlownika.IsMatch(stawka)))
        {
            bledy["stawkaVat"] = ["Niepoprawny klucz stawki VAT."];
        }

        var ryczalt = string.IsNullOrWhiteSpace(d.StawkaRyczaltu) ? null : d.StawkaRyczaltu.Trim();
        if (ryczalt is not null && (ryczalt.Length > MaksymalnaDlugoscStawki || !FormatKluczaSlownika.IsMatch(ryczalt)))
        {
            bledy["stawkaRyczaltu"] = ["Niepoprawna stawka ryczałtu."];
        }

        var gtu = string.IsNullOrWhiteSpace(d.KodGtu) ? null : d.KodGtu.Trim().ToUpperInvariant();
        if (gtu is not null && (gtu.Length > MaksymalnaDlugoscKoduGtu || !FormatKoduGtu.IsMatch(gtu)))
        {
            bledy["kodGtu"] = ["Niepoprawny kod GTU."];
        }

        var pkwiu = string.IsNullOrWhiteSpace(d.Pkwiu) ? null : d.Pkwiu.Trim();
        if (pkwiu is not null && !FormatPkwiu.IsMatch(pkwiu))
        {
            bledy["pkwiu"] = ["PKWiU: cyfry i kropki (np. 62.01.11.0)."];
        }

        var cn = string.IsNullOrWhiteSpace(d.Cn) ? null : d.Cn.Trim();
        if (cn is not null && !FormatCn.IsMatch(cn))
        {
            bledy["cn"] = ["Kod CN: 4–10 cyfr."];
        }

        if (d.Opis is { Length: > MaksymalnaDlugoscOpisu })
        {
            bledy["opis"] = [$"Opis może mieć najwyżej {MaksymalnaDlugoscOpisu} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("katalog.niepoprawny", "Dane pozycji katalogu są niepoprawne.", bledy);
        }

        Kod = kod;
        Nazwa = nazwa!;
        Rodzaj = d.Rodzaj;
        Jednostka = jednostka!;
        CenaNetto = d.CenaNetto;
        Waluta = waluta.Value.Kod;
        StawkaVat = stawka;
        StawkaRyczaltu = ryczalt;
        KodGtu = gtu;
        Pkwiu = pkwiu;
        Cn = cn;
        Opis = string.IsNullOrWhiteSpace(d.Opis) ? null : d.Opis.Trim();
        return Result.Success();
    }
}
