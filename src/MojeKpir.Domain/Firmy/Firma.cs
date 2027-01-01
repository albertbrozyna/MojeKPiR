using System.Text.RegularExpressions;
using NipVo = MojeKpir.Domain.SharedKernel.Identyfikatory.Nip;
using RegonVo = MojeKpir.Domain.SharedKernel.Identyfikatory.Regon;
using MojeKpir.Domain.SharedKernel.Adresy;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Firmy;

public readonly record struct FirmaId(Guid Value) : IStronglyTypedId;

public readonly record struct UstawienieFirmyId(Guid Value) : IStronglyTypedId;

[EventContract("firmy.firma-created", 1)]
public sealed record FirmaUtworzona(Guid TenantId) : IDomainEvent;

[EventContract("firmy.dane-changed", 1)]
public sealed record DaneFirmyZmienione(Guid TenantId) : IDomainEvent;

[EventContract("firmy.ustawienie-changed", 1)]
public sealed record UstawienieFirmyZmienione(Guid TenantId, string Rodzaj, DateOnly ObowiazujeOd, string Wartosc) : IDomainEvent;

/// <summary>Profil firmy (1:1 z tenantem; <c>Id</c> = identyfikator tenanta) wraz z osiami czasu ustawień podatkowych.</summary>
public sealed partial class Firma : AggregateRoot<FirmaId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNazwy = 200;
    public const int MaksymalnaLiczbaPkd = 50;

    private List<UstawienieFirmy> _ustawienia = [];
    private List<string> _kodyPkd = [];

    private Firma()
        : base(new FirmaId(Guid.AllBitsSet))
    {
    }

    private Firma(FirmaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string? Nip { get; private set; }

    public string? Regon { get; private set; }

    public string NazwaPelna { get; private set; } = string.Empty;

    public string? NazwaSkrocona { get; private set; }

    public Adres? AdresSiedziby { get; private set; }

    public Adres? AdresDzialalnosci { get; private set; }

    public IReadOnlyList<string> KodyPkd => _kodyPkd.AsReadOnly();

    public string? Email { get; private set; }

    public string? Telefon { get; private set; }

    public DateOnly? DataRozpoczeciaDzialalnosci { get; private set; }

    public DateOnly? DataRozpoczeciaEwidencji { get; private set; }

    public IReadOnlyCollection<UstawienieFirmy> Ustawienia => _ustawienia.AsReadOnly();

    /// <summary>Firma jest kompletna, gdy ma NIP, adres siedziby i datę rozpoczęcia ewidencji (warunek wystawiania dokumentów).</summary>
    public bool Kompletna => Nip is not null && AdresSiedziby is not null && DataRozpoczeciaEwidencji is not null;

    public static Firma Utworz(TenantId tenantId, string nazwa)
    {
        var firma = new Firma(new FirmaId(tenantId.Value)) { TenantId = tenantId, NazwaPelna = nazwa.Trim() };
        firma.Raise(new FirmaUtworzona(tenantId.Value));
        return firma;
    }

    public Result UzupelnijDane(
        string? nip, string? regon, string? nazwaPelna, string? nazwaSkrocona, Adres? adresSiedziby, Adres? adresDzialalnosci,
        IEnumerable<string>? kodyPkd, string? email, string? telefon, DateOnly? dataRozpoczeciaDzialalnosci, DateOnly? dataRozpoczeciaEwidencji)
    {
        var bledy = new Dictionary<string, string[]>();
        var nazwa = nazwaPelna?.Trim();
        if (string.IsNullOrEmpty(nazwa) || nazwa.Length > MaksymalnaDlugoscNazwy)
        {
            bledy["nazwaPelna"] = [$"Nazwa jest wymagana i może mieć najwyżej {MaksymalnaDlugoscNazwy} znaków."];
        }

        string? nipZnormalizowany = null;
        if (!string.IsNullOrWhiteSpace(nip))
        {
            var n = NipVo.Create(nip);
            if (n.IsFailure)
            {
                bledy["nip"] = [n.Error.Message];
            }
            else
            {
                nipZnormalizowany = n.Value.Value;
            }
        }

        string? regonZnormalizowany = null;
        if (!string.IsNullOrWhiteSpace(regon))
        {
            var r = RegonVo.Create(regon);
            if (r.IsFailure)
            {
                bledy["regon"] = [r.Error.Message];
            }
            else
            {
                regonZnormalizowany = r.Value.Value;
            }
        }

        var pkd = (kodyPkd ?? []).Select(k => k.Trim()).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (pkd.Count > MaksymalnaLiczbaPkd || pkd.Any(k => !FormatPkd().IsMatch(k)))
        {
            bledy["kodyPkd"] = [$"Kody PKD muszą mieć format NN.NN.X (najwyżej {MaksymalnaLiczbaPkd})."];
        }

        if (DataRozpoczeciaEwidencji is { } obecna && dataRozpoczeciaEwidencji != obecna && _ustawienia.Count > 0)
        {
            bledy["dataRozpoczeciaEwidencji"] = ["Nie można zmienić daty rozpoczęcia ewidencji po wprowadzeniu ustawień podatkowych."];
        }

        if (Nip is not null && nipZnormalizowany != Nip)
        {
            bledy["nip"] = ["NIP firmy jest niezmienny; zmiana NIP oznacza nowy podmiot (załóż nową firmę)."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("firma.dane_niepoprawne", "Dane firmy są niepoprawne.", bledy);
        }

        Nip = nipZnormalizowany;
        Regon = regonZnormalizowany;
        NazwaPelna = nazwa!;
        NazwaSkrocona = nazwaSkrocona?.Trim();
        AdresSiedziby = adresSiedziby;
        AdresDzialalnosci = adresDzialalnosci;
        _kodyPkd = pkd;
        Email = email?.Trim();
        Telefon = telefon?.Trim();
        DataRozpoczeciaDzialalnosci = dataRozpoczeciaDzialalnosci;
        DataRozpoczeciaEwidencji = dataRozpoczeciaEwidencji;
        Raise(new DaneFirmyZmienione(TenantId.Value));
        return Result.Success();
    }

    /// <summary>
    /// Dopisuje wartość do osi czasu (append-only): data musi być późniejsza od ostatniej wpisanej dla tego rodzaju
    /// i nie wcześniejsza niż data rozpoczęcia ewidencji. Wartość walidowana wg rodzaju.
    /// </summary>
    public Result<UstawienieFirmy> UstawOd(UstawienieFirmyId id, RodzajUstawienia rodzaj, DateOnly obowiazujeOd, string? wartosc)
    {
        if (DataRozpoczeciaEwidencji is not { } start)
        {
            return Error.BusinessRule("firma.brak_daty_ewidencji", "Najpierw uzupełnij datę rozpoczęcia ewidencji w systemie.");
        }

        if (obowiazujeOd < start)
        {
            return Error.BusinessRule("firma.ustawienie_przed_ewidencja", "Ustawienie nie może obowiązywać przed datą rozpoczęcia ewidencji.");
        }

        var wartoscNormalna = UstawieniaWartosci.Normalizuj(rodzaj, wartosc);
        if (wartoscNormalna is null)
        {
            return Error.Validation("firma.ustawienie_wartosc", $"Niepoprawna wartość ustawienia '{rodzaj}'.");
        }

        var ostatnie = _ustawienia.Where(u => u.Rodzaj == rodzaj).MaxBy(u => u.ObowiazujeOd);
        if (ostatnie is not null && obowiazujeOd <= ostatnie.ObowiazujeOd)
        {
            return Error.Conflict("firma.ustawienie_chronologia", "Data musi być późniejsza niż ostatnia zmiana tego ustawienia.");
        }

        var wpis = new UstawienieFirmy(id, TenantId, Id, rodzaj, obowiazujeOd, wartoscNormalna);
        _ustawienia.Add(wpis);
        Raise(new UstawienieFirmyZmienione(TenantId.Value, rodzaj.ToString(), obowiazujeOd, wartoscNormalna));
        return wpis;
    }

    /// <summary>Wartość ustawienia obowiązująca w danym dniu (ostatnia z <c>ObowiazujeOd ≤ dzień</c>) albo <c>null</c>.</summary>
    public UstawienieFirmy? NaDzien(RodzajUstawienia rodzaj, DateOnly dzien) =>
        _ustawienia.Where(u => u.Rodzaj == rodzaj && u.ObowiazujeOd <= dzien).MaxBy(u => u.ObowiazujeOd);

    [GeneratedRegex(@"^\d{2}\.\d{2}\.[A-Z]$", RegexOptions.CultureInvariant)]
    private static partial Regex FormatPkd();
}

public enum RodzajUstawienia
{
    FormaOpodatkowania = 1,
    StatusVat = 2,
    OkresVat = 3,
    KasowyVat = 4,
    OkresZaliczekPit = 5,
    MetodaKosztow = 6,

    /// <summary>Domyślna stawka ryczałtu — kod z reguły <c>pit.ryczalt</c>; domena sprawdza tylko kształt.</summary>
    StawkaRyczaltu = 7,

    /// <summary>Rejestracja jako podatnik VAT UE (art. 97 ustawy o VAT); brak wpisu — firma jeszcze tego nie podała.</summary>
    RejestracjaVatUe = 8,
}

/// <summary>Punkt osi czasu ustawienia podatkowego (niemutowalny po zapisie).</summary>
public sealed class UstawienieFirmy : Entity<UstawienieFirmyId>, ITenantOwned
{
    private UstawienieFirmy()
        : base(new UstawienieFirmyId(Guid.AllBitsSet))
    {
    }

    internal UstawienieFirmy(UstawienieFirmyId id, TenantId tenantId, FirmaId firmaId, RodzajUstawienia rodzaj, DateOnly od, string wartosc)
        : base(id)
    {
        TenantId = tenantId;
        FirmaId = firmaId;
        Rodzaj = rodzaj;
        ObowiazujeOd = od;
        Wartosc = wartosc;
    }

    public TenantId TenantId { get; private set; }

    public FirmaId FirmaId { get; private set; }

    public RodzajUstawienia Rodzaj { get; private set; }

    public DateOnly ObowiazujeOd { get; private set; }

    public string Wartosc { get; private set; } = string.Empty;
}

/// <summary>Dozwolone wartości ustawień (dane słownikowe modelu, nie reguły podatkowe).</summary>
public static class UstawieniaWartosci
{
    public static IReadOnlyList<string> Dozwolone(RodzajUstawienia rodzaj) => rodzaj switch
    {
        RodzajUstawienia.FormaOpodatkowania => ["Skala", "Liniowy", "Ryczalt"],
        RodzajUstawienia.StatusVat => ["CzynnyPodatnik", "ZwolnionyPodmiotowo", "ZwolnionyPrzedmiotowo"],
        RodzajUstawienia.OkresVat or RodzajUstawienia.OkresZaliczekPit => ["Miesieczny", "Kwartalny"],
        RodzajUstawienia.KasowyVat or RodzajUstawienia.RejestracjaVatUe => ["tak", "nie"],
        RodzajUstawienia.MetodaKosztow => ["Memorialowa", "Uproszczona"],
        _ => [],
    };

    /// <summary>Zwraca kanoniczną postać wartości albo <c>null</c>, gdy niedozwolona.</summary>
    public static string? Normalizuj(RodzajUstawienia rodzaj, string? wartosc) => rodzaj == RodzajUstawienia.StawkaRyczaltu
        ? wartosc?.Trim() is { Length: > 0 and <= 10 } kod && kod.All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterLower(c) || c == '_') ? kod : null
        : Dozwolone(rodzaj).FirstOrDefault(d => string.Equals(d, wartosc?.Trim(), StringComparison.OrdinalIgnoreCase));
}
