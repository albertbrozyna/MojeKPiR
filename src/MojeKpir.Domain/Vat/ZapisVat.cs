using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Vat;

public readonly record struct ZapisVatId(Guid Value) : IStronglyTypedId;

public enum RejestrVat
{
    Sprzedaz = 1,
    Zakup = 2,
}

public enum RodzajZapisuVat
{
    Dokument = 1,

    /// <summary>Odwrócenie zapisu objętego zatwierdzonym rozliczeniem (dokument anulowany).</summary>
    Storno = 2,
}

public enum StatusZapisuVat
{
    /// <summary>Okres ujęcia zależy od zdarzenia, którego jeszcze nie ma (zapłata przy metodzie kasowej, potwierdzenie odbioru korekty).</summary>
    Oczekujacy = 1,
    Ujety = 2,
}

/// <summary>Podstawa i podatek jednej stawki w złotych; <paramref name="Odliczenie"/> — część podatku do odliczenia (tylko zakup).</summary>
public sealed record StawkaZapisuVat(string Stawka, decimal Netto, decimal Vat, decimal Odliczenie);

/// <summary>Dokument źródłowy w postaci potrzebnej ewidencji (kwoty w złotych, korekta — różnice ze znakiem).</summary>
public sealed record DaneZapisuVat(
    RejestrVat Rejestr, Guid DokumentId, string DokumentTyp, string Numer, string? NumerKsef, DateOnly DataWystawienia, StronaFaktury? Kontrahent,
    IReadOnlyList<StawkaZapisuVat> Stawki);

/// <summary>
/// Zapis ewidencji VAT (art. 109 ust. 3 ustawy o VAT, ADR-032): jeden dokument w jednym miesiącu ujęcia. Zapis objęty zatwierdzonym rozliczeniem jest
/// niezmienny — dokument anulowany później odwraca zapis storno, a rozliczenie dostaje kolejną wersję.
/// </summary>
public sealed class ZapisVat : AggregateRoot<ZapisVatId>, ITenantOwned
{
    public const int MaksymalnaDlugoscUzasadnienia = 300;
    public const int MaksymalnaDlugoscKodu = 40;

    private List<StawkaZapisuVat> _stawki = [];

    private ZapisVat()
        : base(new ZapisVatId(Guid.AllBitsSet))
    {
    }

    private ZapisVat(ZapisVatId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RejestrVat Rejestr { get; private set; }

    public RodzajZapisuVat Rodzaj { get; private set; }

    public StatusZapisuVat Status { get; private set; }

    public Guid DokumentId { get; private set; }

    public string DokumentTyp { get; private set; } = string.Empty;

    public string Numer { get; private set; } = string.Empty;

    public string? NumerKsef { get; private set; }

    public DateOnly DataWystawienia { get; private set; }

    /// <summary>Dzień powstania obowiązku podatkowego (sprzedaż) albo prawa do odliczenia (zakup); dla oczekującego — dzień przewidywany bez brakującego zdarzenia.</summary>
    public DateOnly DataVat { get; private set; }

    /// <summary>Pierwszy dzień miesiąca ujęcia; <c>null</c> dla zapisu oczekującego.</summary>
    public DateOnly? Miesiac { get; private set; }

    /// <summary>Kod zasady, która ustaliła okres.</summary>
    public string Zasada { get; private set; } = string.Empty;

    public string? PowodOczekiwania { get; private set; }

    /// <summary>Uzasadnienie okresu wskazanego przez użytkownika.</summary>
    public string? Uzasadnienie { get; private set; }

    public StronaFaktury? Kontrahent { get; private set; }

    public decimal NettoRazem { get; private set; }

    public decimal VatRazem { get; private set; }

    /// <summary>Podatek wpływający na rozliczenie: należny (sprzedaż) albo do odliczenia (zakup).</summary>
    public decimal KwotaPodatku { get; private set; }

    /// <summary>Wersja rozliczenia, która objęła zapis; od tej chwili zapis jest niezmienny.</summary>
    public Guid? RozliczenieId { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public IReadOnlyList<StawkaZapisuVat> Stawki => _stawki;

    public static ZapisVat Utworz(
        ZapisVatId id, TenantId tenantId, DaneZapisuVat dane, string zasada, DateOnly dataVat, DateOnly? miesiac, string? powodOczekiwania, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var z = new ZapisVat(id)
        {
            TenantId = tenantId, Rejestr = dane.Rejestr, Rodzaj = RodzajZapisuVat.Dokument, DokumentId = dane.DokumentId, DokumentTyp = dane.DokumentTyp,
            Numer = dane.Numer, NumerKsef = dane.NumerKsef, DataWystawienia = dane.DataWystawienia, Kontrahent = dane.Kontrahent, Zasada = zasada, DataVat = dataVat,
            UtworzonoO = teraz, _stawki = [.. dane.Stawki],
        };
        z.NettoRazem = z._stawki.Sum(s => s.Netto);
        z.VatRazem = z._stawki.Sum(s => s.Vat);
        z.KwotaPodatku = dane.Rejestr == RejestrVat.Sprzedaz ? z.VatRazem : z._stawki.Sum(s => s.Odliczenie);
        if (powodOczekiwania is not null)
        {
            z.Status = StatusZapisuVat.Oczekujacy;
            z.PowodOczekiwania = powodOczekiwania;
        }
        else
        {
            z.Status = StatusZapisuVat.Ujety;
            z.Miesiac = OkresyVat.PoczatekMiesiaca(miesiac ?? dataVat);
        }

        return z;
    }

    /// <summary>Ujęcie w okresie wskazanym przez użytkownika: data zdarzenia i miesiąc (dopuszczalność miesiąca sprawdza warstwa aplikacji wg danych reguł).</summary>
    public Result Ujmij(DateOnly dataVat, DateOnly miesiac, string? uzasadnienie)
    {
        if (RozliczenieId is not null)
        {
            return Error.BusinessRule("vat.zapis_rozliczony", "Zapis jest objęty zatwierdzonym rozliczeniem i nie można go zmienić.");
        }

        if (uzasadnienie?.Length > MaksymalnaDlugoscUzasadnienia)
        {
            return Error.Validation("vat.uzasadnienie", "Uzasadnienie jest za długie.");
        }

        DataVat = dataVat;
        Miesiac = OkresyVat.PoczatekMiesiaca(miesiac);
        Status = StatusZapisuVat.Ujety;
        PowodOczekiwania = null;
        Uzasadnienie = string.IsNullOrWhiteSpace(uzasadnienie) ? null : uzasadnienie.Trim();
        return Result.Success();
    }

    public Result Rozlicz(Guid rozliczenieId)
    {
        if (Status != StatusZapisuVat.Ujety || RozliczenieId is not null)
        {
            return Error.BusinessRule("vat.zapis_rozliczony", "Zapis jest już rozliczony albo oczekuje na okres ujęcia.");
        }

        RozliczenieId = rozliczenieId;
        return Result.Success();
    }

    /// <summary>Zapis odwracający w tym samym miesiącu — tylko dla zapisu już rozliczonego (nierozliczony wystarczy usunąć).</summary>
    public Result<ZapisVat> Storno(ZapisVatId id, DateTimeOffset teraz)
    {
        if (RozliczenieId is null || Rodzaj == RodzajZapisuVat.Storno)
        {
            return Error.BusinessRule("vat.storno_niedozwolone", "Storno dotyczy tylko zapisu objętego rozliczeniem.");
        }

        return new ZapisVat(id)
        {
            TenantId = TenantId, Rejestr = Rejestr, Rodzaj = RodzajZapisuVat.Storno, Status = StatusZapisuVat.Ujety, DokumentId = DokumentId, DokumentTyp = DokumentTyp,
            Numer = Numer, NumerKsef = NumerKsef, DataWystawienia = DataWystawienia, DataVat = DataVat, Miesiac = Miesiac, Zasada = Zasada, Kontrahent = Kontrahent,
            NettoRazem = -NettoRazem, VatRazem = -VatRazem, KwotaPodatku = -KwotaPodatku, UtworzonoO = teraz,
            _stawki = [.. _stawki.Select(s => new StawkaZapisuVat(s.Stawka, -s.Netto, -s.Vat, -s.Odliczenie))],
        };
    }
}
