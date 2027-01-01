using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Rozrachunki;

public readonly record struct RozrachunekId(Guid Value) : IStronglyTypedId;

public enum RodzajRozrachunku
{
    /// <summary>Ktoś jest winien pieniądze firmie.</summary>
    Naleznosc = 1,

    /// <summary>Firma jest winna pieniądze.</summary>
    Zobowiazanie = 2,
}

public enum ZrodloRozrachunku
{
    Faktura = 1,
    Zakup = 2,

    /// <summary>Wpisany przez użytkownika, np. stan otwarcia.</summary>
    Reczny = 3,

    /// <summary>Nota odsetkowa; od niej samej odsetki się nie należą.</summary>
    Nota = 4,
}

public enum StatusRozrachunku
{
    Otwarty = 1,
    CzesciowoRozliczony = 2,
    Rozliczony = 3,

    /// <summary>Zapłacono więcej niż wynosi kwota (np. po korekcie) — różnica jest do zwrotu.</summary>
    Nadplata = 4,
    Anulowany = 5,
}

/// <summary>Rozrachunek zapłacony w całości — sygnał dla modułów, które czekają na zapłatę dokumentu.</summary>
[EventContract("rozrachunek.settled", 1)]
public sealed record RozrachunekRozliczony(Guid TenantId, Guid RozrachunekId, Guid? DokumentId, DateOnly Dzien) : IDomainEvent;

[EventContract("rozrachunek.reopened", 1)]
public sealed record RozrachunekOtwartyPonownie(Guid TenantId, Guid RozrachunekId, Guid? DokumentId) : IDomainEvent;

/// <summary>Zmiana kwoty rozrachunku przez dokument korygujący.</summary>
public sealed class ZmianaRozrachunku : ITenantOwned
{
    private ZmianaRozrachunku()
    {
    }

    internal ZmianaRozrachunku(RozrachunekId rozrachunekId, TenantId tenantId, DokumentKorygujacy dokument)
    {
        RozrachunekId = rozrachunekId;
        TenantId = tenantId;
        DokumentId = dokument.DokumentId;
        Numer = dokument.Numer;
        Data = dokument.Data;
        Kwota = dokument.Kwota;
    }

    public RozrachunekId RozrachunekId { get; private set; }

    public Guid DokumentId { get; private set; }

    public TenantId TenantId { get; private set; }

    public string Numer { get; private set; } = string.Empty;

    public DateOnly Data { get; private set; }

    public decimal Kwota { get; private set; }
}

/// <summary>Korekta dokumentu z różnicą ze znakiem.</summary>
public sealed record DokumentKorygujacy(Guid DokumentId, string Numer, DateOnly Data, decimal Kwota);

public sealed record DaneRozrachunku(
    RodzajRozrachunku Rodzaj, ZrodloRozrachunku Zrodlo, Guid? DokumentId, string Numer, Guid? KontrahentId, string? KontrahentNazwa, string? KontrahentNip,
    DateOnly DataDokumentu, DateOnly? Termin, string Waluta, decimal Kwota, string? Uwagi = null);

/// <summary>
/// Należność albo zobowiązanie z jednego dokumentu (ADR-033). <see cref="Saldo"/> = kwota po korektach minus zapłacono; ujemne oznacza kwotę do zwrotu.
/// Rozliczenie zawsze zbliża saldo do zera i nigdy go nie przekracza.
/// </summary>
public sealed class Rozrachunek : AggregateRoot<RozrachunekId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNumeru = 100;
    public const int MaksymalnaDlugoscNazwy = 240;
    public const int MaksymalnaDlugoscUwag = 500;
    public const decimal MaksymalnaKwota = 999_999_999_999.99m;

    private readonly List<ZmianaRozrachunku> _zmiany = [];

    private Rozrachunek()
        : base(new RozrachunekId(Guid.AllBitsSet))
    {
    }

    private Rozrachunek(RozrachunekId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public RodzajRozrachunku Rodzaj { get; private set; }

    public ZrodloRozrachunku Zrodlo { get; private set; }

    public Guid? DokumentId { get; private set; }

    public string Numer { get; private set; } = string.Empty;

    public Guid? KontrahentId { get; private set; }

    public string? KontrahentNazwa { get; private set; }

    public string? KontrahentNip { get; private set; }

    public DateOnly DataDokumentu { get; private set; }

    public DateOnly? Termin { get; private set; }

    public string Waluta { get; private set; } = "PLN";

    /// <summary>Kwota dokumentu razem z korektami.</summary>
    public decimal Kwota { get; private set; }

    public decimal Rozliczono { get; private set; }

    public decimal Saldo { get; private set; }

    /// <summary>Dzień zapłaty, która zamknęła rozrachunek; <c>null</c>, dopóki saldo nie jest zerowe.</summary>
    public DateOnly? DataRozliczenia { get; private set; }

    public bool Anulowany { get; private set; }

    public string? Uwagi { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public IReadOnlyList<ZmianaRozrachunku> Zmiany => _zmiany;

    public StatusRozrachunku Status =>
        Saldo < 0m ? StatusRozrachunku.Nadplata
        : Anulowany ? StatusRozrachunku.Anulowany
        : Saldo == 0m ? StatusRozrachunku.Rozliczony
        : Rozliczono == 0m ? StatusRozrachunku.Otwarty
        : StatusRozrachunku.CzesciowoRozliczony;

    public bool Przeterminowany(DateOnly dzien) => Saldo > 0m && Termin < dzien;

    /// <summary>
    /// Saldo na koniec dnia: bez korekt i zapłat z późniejszą datą, a przed datą dokumentu — same zapłaty. Anulowany dokument i cofnięte przypisanie liczą się tak, jakby ich nigdy nie było.
    /// </summary>
    public decimal SaldoNaDzien(DateOnly dzien, IEnumerable<Platnosc> platnosci)
    {
        ArgumentNullException.ThrowIfNull(platnosci);
        var kwota = Anulowany || DataDokumentu > dzien ? 0m : Kwota - _zmiany.Where(z => z.Data > dzien).Sum(z => z.Kwota);
        var zaplacono = platnosci.Where(p => !p.Anulowana && p.Data <= dzien)
            .Sum(p => p.Alokacje.Where(a => a.RozrachunekId == Id).Sum(a => a.Kwota) * (Splaca(p.Kierunek) ? 1m : -1m));
        return kwota - zaplacono;
    }

    public static Result<Rozrachunek> Utworz(RozrachunekId id, TenantId tenantId, DaneRozrachunku dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var bledy = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(dane.Numer) || dane.Numer.Trim().Length > MaksymalnaDlugoscNumeru)
        {
            bledy["numer"] = [$"Numer jest wymagany i ma najwyżej {MaksymalnaDlugoscNumeru} znaków."];
        }

        if (Math.Abs(dane.Kwota) > MaksymalnaKwota || decimal.Round(dane.Kwota, 2) != dane.Kwota || (dane.Zrodlo == ZrodloRozrachunku.Reczny && dane.Kwota <= 0m))
        {
            bledy["kwota"] = ["Kwota musi być dodatnia i mieć najwyżej 2 miejsca po przecinku."];
        }

        if (dane.Waluta is not { Length: 3 })
        {
            bledy["waluta"] = ["Waluta to trzyliterowy kod."];
        }

        if (dane.KontrahentNazwa?.Length > MaksymalnaDlugoscNazwy)
        {
            bledy["kontrahentNazwa"] = [$"Nazwa ma najwyżej {MaksymalnaDlugoscNazwy} znaków."];
        }

        if (dane.Uwagi?.Length > MaksymalnaDlugoscUwag)
        {
            bledy["uwagi"] = [$"Uwagi mają najwyżej {MaksymalnaDlugoscUwag} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("rozrachunek.nieprawidlowy", "Dane rozrachunku są nieprawidłowe.", bledy);
        }

        return new Rozrachunek(id)
        {
            TenantId = tenantId, Rodzaj = dane.Rodzaj, Zrodlo = dane.Zrodlo, DokumentId = dane.DokumentId, Numer = dane.Numer.Trim(), KontrahentId = dane.KontrahentId,
            KontrahentNazwa = Pusty(dane.KontrahentNazwa), KontrahentNip = Pusty(dane.KontrahentNip), DataDokumentu = dane.DataDokumentu, Termin = dane.Termin,
            Waluta = dane.Waluta.ToUpperInvariant(), Kwota = dane.Kwota, Saldo = dane.Kwota, Uwagi = Pusty(dane.Uwagi), UtworzonoO = teraz,
            DataRozliczenia = dane.Kwota == 0m ? dane.DataDokumentu : null,
        };
    }

    /// <summary>Korekta dokumentu zmienia kwotę o różnicę ze znakiem; ten sam dokument działa tylko raz.</summary>
    public bool Zmien(DokumentKorygujacy zmiana)
    {
        ArgumentNullException.ThrowIfNull(zmiana);
        if (Anulowany || zmiana.DokumentId == DokumentId || _zmiany.Exists(z => z.DokumentId == zmiana.DokumentId))
        {
            return false;
        }

        _zmiany.Add(new ZmianaRozrachunku(Id, TenantId, zmiana));
        Przelicz(Kwota + zmiana.Kwota, Rozliczono, zmiana.Data);
        return true;
    }

    /// <summary>Dokument korygujący anulowany — jego różnica znika.</summary>
    public bool CofnijZmiane(Guid dokumentId, DateOnly dzien)
    {
        if (_zmiany.Find(z => z.DokumentId == dokumentId) is not { } zmiana)
        {
            return false;
        }

        _zmiany.Remove(zmiana);
        Przelicz(Anulowany ? 0m : Kwota - zmiana.Kwota, Rozliczono, dzien);
        return true;
    }

    /// <summary>Dokument anulowany: kwota spada do zera, a to, co już zapłacono, jest do zwrotu.</summary>
    public void Anuluj(DateOnly dzien)
    {
        if (!Anulowany)
        {
            Anulowany = true;
            Przelicz(0m, Rozliczono, dzien);
        }
    }

    /// <summary>Czy płatność w tym kierunku zmniejsza kwotę do zapłaty (a nie jest zwrotem nadpłaty).</summary>
    public bool Splaca(KierunekPlatnosci kierunek) => (Rodzaj == RodzajRozrachunku.Naleznosc) == (kierunek == KierunekPlatnosci.Wplyw);

    internal Result Rozlicz(KierunekPlatnosci kierunek, decimal kwota, DateOnly dzien)
    {
        var splata = Splaca(kierunek);
        if (splata ? Saldo <= 0m : Saldo >= 0m)
        {
            return Error.BusinessRule(
                "rozrachunek.kierunek", splata ? "Rozrachunek nie ma już kwoty do zapłaty." : "Zwrot można przypisać tylko do rozrachunku z nadpłatą.");
        }

        if (kwota > Math.Abs(Saldo))
        {
            return Error.BusinessRule("rozrachunek.przekroczone_saldo", "Kwota jest większa niż saldo rozrachunku.").WithArgs(("saldo", Math.Abs(Saldo)));
        }

        Przelicz(Kwota, Rozliczono + (splata ? kwota : -kwota), dzien);
        return Result.Success();
    }

    internal void Cofnij(KierunekPlatnosci kierunek, decimal kwota, DateOnly dzien) => Przelicz(Kwota, Rozliczono - (Splaca(kierunek) ? kwota : -kwota), dzien);

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private void Przelicz(decimal kwota, decimal rozliczono, DateOnly dzien)
    {
        var bylo = DataRozliczenia is not null;
        (Kwota, Rozliczono, Saldo) = (kwota, rozliczono, kwota - rozliczono);
        DataRozliczenia = Saldo == 0m ? DataRozliczenia > dzien ? DataRozliczenia : dzien : null;
        if (Saldo == 0m && !bylo && Rozliczono != 0m)
        {
            Raise(new RozrachunekRozliczony(TenantId.Value, Id.Value, DokumentId, dzien));
        }
        else if (Saldo > 0m && bylo)
        {
            Raise(new RozrachunekOtwartyPonownie(TenantId.Value, Id.Value, DokumentId));
        }
    }
}
