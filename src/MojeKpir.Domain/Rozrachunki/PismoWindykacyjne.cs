using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Rozrachunki;

public readonly record struct PismoWindykacyjneId(Guid Value) : IStronglyTypedId;

public readonly record struct WysylkaPismaId(Guid Value) : IStronglyTypedId;

[EventContract("pismo_windykacyjne.issued", 1)]
public sealed record PismoWindykacyjneWystawione(Guid TenantId, Guid PismoId, string Rodzaj) : IDomainEvent;

[EventContract("pismo_windykacyjne.cancelled", 1)]
public sealed record PismoWindykacyjneAnulowane(Guid TenantId, Guid PismoId, string Rodzaj) : IDomainEvent;

[EventContract("pismo_windykacyjne.email_requested", 1)]
public sealed record WysylkaPismaZlecona(Guid TenantId, Guid WysylkaId, Guid PismoId) : IDomainEvent;

/// <summary>Rekompensata za koszty odzyskiwania należności: kwota w euro i jej równowartość w złotych.</summary>
public sealed record RekompensataPozycji(decimal Euro, decimal Kurs, string TabelaNbp, DateOnly DataTabeli, decimal Kwota);

/// <summary>Należność objęta pismem — stan z dnia wystawienia.</summary>
public sealed record PozycjaPisma(
    Guid RozrachunekId, string Numer, DateOnly DataDokumentu, DateOnly Termin, decimal Kwota, decimal Saldo, IReadOnlyList<OkresOdsetek> Okresy, RekompensataPozycji? Rekompensata)
{
    public decimal Odsetki => Okresy.Sum(o => o.Odsetki);
}

/// <summary>Dane strony pisma z dnia wystawienia.</summary>
public sealed record StronaPisma(string Nazwa, string? Nip, string? Adres);

public sealed record DanePisma(
    string Rodzaj, bool NaliczaObciazenie, string Numer, StronaPisma Wierzyciel, Guid? KontrahentId, string DluznikNazwa, string? DluznikNip, string? DluznikAdres, DateOnly DataWystawienia, DateOnly TerminZaplaty,
    string Waluta, string? RodzajOdsetek, string Tresc, string Jezyk, IReadOnlyList<PozycjaPisma> Pozycje);

/// <summary>
/// Pismo do dłużnika (nota odsetkowa, wezwanie do zapłaty; ADR-089). Po wystawieniu niezmienne — pomyłkę się anuluje. Pismo, które nalicza obciążenie (nota), żąda samych odsetek
/// i rekompensaty; wezwanie — zaległości razem z nimi.
/// </summary>
public sealed class PismoWindykacyjne : AggregateRoot<PismoWindykacyjneId>, ITenantOwned
{
    public const int MaksymalnaDlugoscTresci = 4000;
    public const int MaksymalnaDlugoscPowodu = 300;
    public const int MaksymalnaDlugoscAdresu = 500;
    public const int MaksymalnieNaleznosci = 100;

    private readonly List<PozycjaPisma> _pozycje = [];

    private PismoWindykacyjne()
        : base(new PismoWindykacyjneId(Guid.AllBitsSet))
    {
    }

    private PismoWindykacyjne(PismoWindykacyjneId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Rodzaj { get; private set; } = string.Empty;

    /// <summary>Kwota pisma jest nowym długiem kontrahenta (nota), a nie przypomnieniem o starym.</summary>
    public bool NaliczaObciazenie { get; private set; }

    public string Numer { get; private set; } = string.Empty;

    public string WierzycielNazwa { get; private set; } = string.Empty;

    public string? WierzycielNip { get; private set; }

    public string? WierzycielAdres { get; private set; }

    public Guid? KontrahentId { get; private set; }

    public string DluznikNazwa { get; private set; } = string.Empty;

    public string? DluznikNip { get; private set; }

    public string? DluznikAdres { get; private set; }

    public DateOnly DataWystawienia { get; private set; }

    public DateOnly TerminZaplaty { get; private set; }

    public string Waluta { get; private set; } = string.Empty;

    public string? RodzajOdsetek { get; private set; }

    public string Tresc { get; private set; } = string.Empty;

    public string Jezyk { get; private set; } = string.Empty;

    public decimal Zaleglosc { get; private set; }

    public decimal Odsetki { get; private set; }

    public decimal Rekompensata { get; private set; }

    public decimal Razem { get; private set; }

    public bool Anulowane { get; private set; }

    public string? PowodAnulowania { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public IReadOnlyList<PozycjaPisma> Pozycje => _pozycje;

    public static Result<PismoWindykacyjne> Wystaw(PismoWindykacyjneId id, TenantId tenantId, DanePisma dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var bledy = new Dictionary<string, string[]>();
        if (dane.Pozycje.Count is 0 or > MaksymalnieNaleznosci)
        {
            bledy["rozrachunki"] = [$"Wskaż od 1 do {MaksymalnieNaleznosci} należności po terminie."];
        }

        if (dane.TerminZaplaty < dane.DataWystawienia)
        {
            bledy["terminZaplaty"] = ["Termin zapłaty nie może być wcześniejszy niż data pisma."];
        }

        if (string.IsNullOrWhiteSpace(dane.Tresc) || dane.Tresc.Length > MaksymalnaDlugoscTresci)
        {
            bledy["tresc"] = [$"Treść jest wymagana i ma najwyżej {MaksymalnaDlugoscTresci} znaków."];
        }

        if (string.IsNullOrWhiteSpace(dane.DluznikNazwa))
        {
            bledy["rozrachunki"] = ["Należność nie ma kontrahenta."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("windykacja.nieprawidlowe", "Dane pisma są nieprawidłowe.", bledy);
        }

        var (zaleglosc, odsetki, rekompensata) = Sumy(dane.Pozycje);
        var razem = odsetki + rekompensata + (dane.NaliczaObciazenie ? 0m : zaleglosc);
        if (razem <= 0m)
        {
            return Error.BusinessRule("windykacja.bez_kwoty", "Nie ma czego żądać — wyliczona kwota wynosi zero.");
        }

        var p = new PismoWindykacyjne(id)
        {
            TenantId = tenantId, Rodzaj = dane.Rodzaj, NaliczaObciazenie = dane.NaliczaObciazenie, Numer = dane.Numer, WierzycielNazwa = dane.Wierzyciel.Nazwa,
            WierzycielNip = dane.Wierzyciel.Nip, WierzycielAdres = dane.Wierzyciel.Adres, KontrahentId = dane.KontrahentId, DluznikNazwa = dane.DluznikNazwa.Trim(),
            DluznikNip = dane.DluznikNip, DluznikAdres = dane.DluznikAdres, DataWystawienia = dane.DataWystawienia, TerminZaplaty = dane.TerminZaplaty, Waluta = dane.Waluta,
            RodzajOdsetek = dane.RodzajOdsetek, Tresc = dane.Tresc.Trim(), Jezyk = dane.Jezyk, Zaleglosc = zaleglosc, Odsetki = odsetki, Rekompensata = rekompensata, Razem = razem, UtworzonoO = teraz,
        };
        p._pozycje.AddRange(dane.Pozycje);
        p.Raise(new PismoWindykacyjneWystawione(tenantId.Value, id.Value, p.Rodzaj));
        return p;
    }

    public static (decimal Zaleglosc, decimal Odsetki, decimal Rekompensata) Sumy(IReadOnlyCollection<PozycjaPisma> pozycje) =>
        (pozycje.Sum(x => x.Saldo), pozycje.Sum(x => x.Odsetki), pozycje.Sum(x => x.Rekompensata?.Kwota ?? 0m));

    public Result Anuluj(string powod)
    {
        if (Anulowane)
        {
            return Error.BusinessRule("windykacja.anulowane", "Pismo jest już anulowane.");
        }

        if (string.IsNullOrWhiteSpace(powod) || powod.Trim().Length > MaksymalnaDlugoscPowodu)
        {
            return Error.Validation(
                "windykacja.powod", "Podaj powód anulowania.", new Dictionary<string, string[]> { ["powod"] = [$"Powód jest wymagany i ma najwyżej {MaksymalnaDlugoscPowodu} znaków."] });
        }

        (Anulowane, PowodAnulowania) = (true, powod.Trim());
        Raise(new PismoWindykacyjneAnulowane(TenantId.Value, Id.Value, Rodzaj));
        return Result.Success();
    }
}

/// <summary>Wysyłka pisma na jeden adres — zasady jak przy <see cref="WysylkaFaktury"/>.</summary>
public sealed class WysylkaPisma : AggregateRoot<WysylkaPismaId>, ITenantOwned
{
    private WysylkaPisma()
        : base(new WysylkaPismaId(Guid.AllBitsSet))
    {
    }

    private WysylkaPisma(WysylkaPismaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public PismoWindykacyjneId PismoId { get; private set; }

    public string Adres { get; private set; } = string.Empty;

    public string Temat { get; private set; } = string.Empty;

    public string Tresc { get; private set; } = string.Empty;

    public StatusWysylki Status { get; private set; }

    public DateTimeOffset ZleconoO { get; private set; }

    public DateTimeOffset? ZakonczonoO { get; private set; }

    public string? KodBledu { get; private set; }

    public static Result<WysylkaPisma> Zlec(WysylkaPismaId id, PismoWindykacyjne pismo, string adres, string temat, string tresc, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(pismo);
        ArgumentNullException.ThrowIfNull(temat);
        if (pismo.Anulowane)
        {
            return Error.BusinessRule("windykacja.anulowane", "Pismo jest już anulowane.");
        }

        if (temat.Any(char.IsControl))
        {
            return Error.Validation("faktura.wysylka_temat", "Temat nie może zawierać znaków sterujących.", new Dictionary<string, string[]> { ["temat"] = ["Temat musi być jednym wierszem."] });
        }

        var w = new WysylkaPisma(id) { TenantId = pismo.TenantId, PismoId = pismo.Id, Adres = adres, Temat = temat, Tresc = tresc, Status = StatusWysylki.Oczekuje, ZleconoO = teraz };
        w.Raise(new WysylkaPismaZlecona(pismo.TenantId.Value, id.Value, pismo.Id.Value));
        return w;
    }

    public void Zakoncz(string? kodBledu, DateTimeOffset teraz)
    {
        if (Status == StatusWysylki.Oczekuje)
        {
            (Status, KodBledu, ZakonczonoO) = (kodBledu is null ? StatusWysylki.Wyslana : StatusWysylki.Nieudana, kodBledu, teraz);
        }
    }
}
