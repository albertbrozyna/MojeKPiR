using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Kontrahenci;

public readonly record struct WeryfikacjaKontrahentaId(Guid Value) : IStronglyTypedId;

public enum RodzajWeryfikacji
{
    /// <summary>Status podatnika w wykazie podatników VAT (art. 96b ustawy o VAT).</summary>
    WykazStatus = 1,

    /// <summary>Rachunek przypisany do podatnika w wykazie.</summary>
    WykazRachunek = 2,

    /// <summary>Ważność numeru VAT UE.</summary>
    Vies = 3,
}

public enum WynikWeryfikacji
{
    Potwierdzony = 1,

    /// <summary>Źródło odpowiedziało, że danych nie potwierdza.</summary>
    Niepotwierdzony = 2,

    /// <summary>Źródło nie dało odpowiedzi — nic z tego nie wynika o kontrahencie.</summary>
    Nieustalony = 3,
}

public enum ZrodloWeryfikacji
{
    /// <summary>Odpowiedź usługi na to sprawdzenie.</summary>
    Online = 1,

    /// <summary>Odpowiedź usługi zapamiętana z wcześniejszego sprawdzenia.</summary>
    Cache = 2,

    /// <summary>Zapamiętana odpowiedź użyta, bo połączenie z usługami jest wyłączone.</summary>
    Offline = 3,

    Brak = 4,
}

/// <summary>Status rachunku kontrahenta wobec wykazu podatników VAT.</summary>
public static class StatusRachunku
{
    public const string DoWeryfikacji = "DoWeryfikacji";
    public const string NaWykazie = "NaWykazie";
    public const string SpozaWykazu = "SpozaWykazu";

    /// <summary>Właściciel nie jest podatnikiem VAT czynnym, więc jego rachunków w wykazie nie ma i skutki zapłaty poza wykaz go nie dotyczą.</summary>
    public const string BezPodatnikaCzynnego = "BezPodatnikaCzynnego";
}

/// <summary>Rachunek kontrahenta przestał być (albo nie jest) w wykazie podatników VAT.</summary>
[EventContract("kontrahenci.account-off-whitelist", 1)]
public sealed record RachunekSpozaBialejListyWykryty(Guid TenantId, Guid KontrahentId, Guid RachunekId, DateOnly NaDzien) : IDomainEvent;

public sealed record DaneWeryfikacji(
    RodzajWeryfikacji Rodzaj, string Identyfikator, DateOnly NaDzien, WynikWeryfikacji Wynik, ZrodloWeryfikacji Zrodlo, string? KodStatusu = null, string? IdentyfikatorZapytania = null,
    string? CzasZrodla = null, DateTimeOffset? PobranoO = null, bool Nieaktualna = false, string? Powod = null, Guid? RachunekId = null, string? RachunekMaskowany = null);

/// <summary>
/// Dowód jednego sprawdzenia kontrahenta: co sprawdzono, na który dzień, co odpowiedziało źródło i pod jakim identyfikatorem zapytania (ADR-095). Niezmienny.
/// Nie zawiera pełnego numeru rachunku ani nazwy z rejestru.
/// </summary>
public sealed class WeryfikacjaKontrahenta : AggregateRoot<WeryfikacjaKontrahentaId>, ITenantOwned
{
    public const int DlugoscIdentyfikatora = 40;
    public const int DlugoscTekstuZrodla = 80;

    private WeryfikacjaKontrahenta()
        : base(new WeryfikacjaKontrahentaId(Guid.AllBitsSet))
    {
    }

    private WeryfikacjaKontrahenta(WeryfikacjaKontrahentaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public KontrahentId KontrahentId { get; private set; }

    public Guid? RachunekId { get; private set; }

    public string? RachunekMaskowany { get; private set; }

    public RodzajWeryfikacji Rodzaj { get; private set; }

    /// <summary>NIP albo numer VAT UE, którego dotyczyło zapytanie — kontrahent może go później zmienić.</summary>
    public string Identyfikator { get; private set; } = string.Empty;

    /// <summary>Dzień, którego dotyczy odpowiedź.</summary>
    public DateOnly NaDzien { get; private set; }

    public WynikWeryfikacji Wynik { get; private set; }

    /// <summary>Status podany przez źródło, np. <c>Czynny</c>.</summary>
    public string? KodStatusu { get; private set; }

    public string? IdentyfikatorZapytania { get; private set; }

    /// <summary>Czas odpowiedzi podany przez źródło, w jego zapisie.</summary>
    public string? CzasZrodla { get; private set; }

    public ZrodloWeryfikacji Zrodlo { get; private set; }

    /// <summary>Chwila, w której program otrzymał odpowiedź ze źródła.</summary>
    public DateTimeOffset? PobranoO { get; private set; }

    /// <summary>Odpowiedź dotyczy innego dnia niż sprawdzany.</summary>
    public bool Nieaktualna { get; private set; }

    /// <summary>Kod powodu, dla którego nie ma aktualnej odpowiedzi.</summary>
    public string? Powod { get; private set; }

    public DateTimeOffset WykonanoO { get; private set; }

    public static WeryfikacjaKontrahenta Zapisz(WeryfikacjaKontrahentaId id, TenantId tenantId, KontrahentId kontrahentId, DaneWeryfikacji dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentException.ThrowIfNullOrWhiteSpace(dane.Identyfikator);
        if ((dane.Wynik == WynikWeryfikacji.Nieustalony) != (dane.Zrodlo == ZrodloWeryfikacji.Brak))
        {
            throw new ArgumentException("Wynik nieustalony to dokładnie brak odpowiedzi źródła.", nameof(dane));
        }

        return new WeryfikacjaKontrahenta(id)
        {
            TenantId = tenantId,
            KontrahentId = kontrahentId,
            RachunekId = dane.RachunekId,
            RachunekMaskowany = dane.RachunekMaskowany,
            Rodzaj = dane.Rodzaj,
            Identyfikator = dane.Identyfikator,
            NaDzien = dane.NaDzien,
            Wynik = dane.Wynik,
            KodStatusu = Skroc(dane.KodStatusu),
            IdentyfikatorZapytania = Skroc(dane.IdentyfikatorZapytania),
            CzasZrodla = Skroc(dane.CzasZrodla),
            Zrodlo = dane.Zrodlo,
            PobranoO = dane.PobranoO,
            Nieaktualna = dane.Nieaktualna,
            Powod = dane.Powod,
            WykonanoO = teraz,
        };
    }

    private static string? Skroc(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is { Length: > DlugoscTekstuZrodla } d ? d[..DlugoscTekstuZrodla] : s.Trim();
}
