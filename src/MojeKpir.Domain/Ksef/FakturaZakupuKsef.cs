using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ksef;

public readonly record struct FakturaZakupuKsefId(Guid Value) : IStronglyTypedId;

public readonly record struct PlikFakturyZakupuKsefId(Guid Value) : IStronglyTypedId;

/// <summary>Faktura z KSeF ma dokument zakupu; <paramref name="Powiazana"/> — dokument istniał wcześniej.</summary>
[EventContract("ksef.purchase_invoice_imported", 1)]
public sealed record FakturaKsefZaimportowana(Guid TenantId, Guid FakturaKsefId, Guid DokumentId, bool Powiazana) : IDomainEvent;

[EventContract("ksef.purchase_invoice_skipped", 1)]
public sealed record FakturaKsefPominieta(Guid TenantId, Guid FakturaKsefId) : IDomainEvent;

[EventContract("ksef.purchase_invoice_restored", 1)]
public sealed record FakturaKsefPrzywrocona(Guid TenantId, Guid FakturaKsefId) : IDomainEvent;

public enum StatusFakturyZakupuKsef
{
    Wykryta = 1,
    Zaimportowana = 2,
    Pominieta = 3,
}

public enum StatusPlikuZakupuKsef
{
    Oczekuje = 1,
    Pobrany = 2,

    /// <summary>Plik nie zgadza się z danymi KSeF albo wyczerpano próby pobrania — decyduje człowiek.</summary>
    Blad = 3,
}

/// <summary>Dane faktury z listy KSeF — niezmienne po zapisaniu.</summary>
public sealed record MetadaneFakturyKsef(
    string NumerKsef, string NumerFaktury, DateOnly DataWystawienia, DateTimeOffset DataNadania, DateTimeOffset DataZapisu, string SprzedawcaNip, string? SprzedawcaNazwa,
    decimal Netto, decimal Vat, decimal Brutto, string Waluta, string Rodzaj, string KodSystemowy, string Skrot, bool Samofakturowanie, bool Zalacznik, NabywcaFakturyKsef? Nabywca = null)
{
    public const int MaksNumeruKsef = 36;
    public const int MaksNumeruFaktury = 256;
    public const int MaksNazwy = 512;
    public const int DlugoscSkrotu = 44;
}

/// <summary>Nabywca z listy KSeF; <paramref name="Rodzaj"/> — <c>Nip</c>, <c>VatUe</c>, <c>Other</c> albo <c>None</c> (bez identyfikatora, np. konsument).</summary>
public sealed record NabywcaFakturyKsef(string Rodzaj, string? Identyfikator, string? Nazwa)
{
    public const int MaksRodzaju = 16;
    public const int MaksIdentyfikatora = 50;
}

/// <summary>Faktura zakupu wykryta w KSeF: <c>Wykryta → Zaimportowana | Pominieta</c>, z możliwością powrotu do <c>Wykryta</c>.</summary>
public sealed class FakturaZakupuKsef : AggregateRoot<FakturaZakupuKsefId>, ITenantOwned
{
    public const int MaksPowodu = 500;
    public const int MaksOpisu = 500;

    public const string ProblemNumer = "numer";
    public const string ProblemSkrot = "skrot";
    public const string ProblemTresc = "tresc";
    public const string ProblemPobranie = "pobranie";

    private FakturaZakupuKsef()
        : base(new FakturaZakupuKsefId(Guid.AllBitsSet))
    {
    }

    private FakturaZakupuKsef(FakturaZakupuKsefId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public SrodowiskoKsef Srodowisko { get; private set; }

    public string NumerKsef { get; private set; } = string.Empty;

    public string NumerFaktury { get; private set; } = string.Empty;

    public DateOnly DataWystawienia { get; private set; }

    /// <summary>Chwila nadania numeru KSeF — zarazem data otrzymania faktury.</summary>
    public DateTimeOffset DataNadania { get; private set; }

    public DateTimeOffset DataZapisu { get; private set; }

    public string SprzedawcaNip { get; private set; } = string.Empty;

    public string? SprzedawcaNazwa { get; private set; }

    public decimal Netto { get; private set; }

    /// <summary>Podatek w złotych, także dla faktury w walucie obcej.</summary>
    public decimal Vat { get; private set; }

    public decimal Brutto { get; private set; }

    public string Waluta { get; private set; } = string.Empty;

    public string Rodzaj { get; private set; } = string.Empty;

    public string KodSystemowy { get; private set; } = string.Empty;

    /// <summary>SHA-256 pliku (Base64) z listy KSeF.</summary>
    public string Skrot { get; private set; } = string.Empty;

    public bool Samofakturowanie { get; private set; }

    public bool Zalacznik { get; private set; }

    public DateTimeOffset WykrytoO { get; private set; }

    public StatusFakturyZakupuKsef Status { get; private set; }

    public StatusPlikuZakupuKsef StatusPliku { get; private set; }

    public int Proby { get; private set; }

    public DateTimeOffset? NastepnaProbaO { get; private set; }

    /// <summary>Kod problemu z plikiem (stałe <c>Problem*</c>); tekst dla użytkownika pochodzi z tłumaczeń.</summary>
    public string? Problem { get; private set; }

    public string? OpisProblemu { get; private set; }

    public Guid? DokumentId { get; private set; }

    /// <summary>Dokument zakupu był w programie przed importem — nie utworzono drugiego.</summary>
    public bool Powiazana { get; private set; }

    public string? Powod { get; private set; }

    public Guid? RozpatrzylKto { get; private set; }

    public DateTimeOffset? RozpatrzonoO { get; private set; }

    public bool CzyKorekta => Rodzaj.StartsWith("Kor", StringComparison.OrdinalIgnoreCase);

    public static FakturaZakupuKsef Wykryj(FakturaZakupuKsefId id, TenantId tenantId, SrodowiskoKsef srodowisko, MetadaneFakturyKsef m, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(m);
        var f = new FakturaZakupuKsef(id)
        {
            TenantId = tenantId, Srodowisko = srodowisko, NumerKsef = m.NumerKsef, NumerFaktury = m.NumerFaktury, DataWystawienia = m.DataWystawienia,
            DataNadania = m.DataNadania.ToUniversalTime(), DataZapisu = m.DataZapisu.ToUniversalTime(), SprzedawcaNip = m.SprzedawcaNip,
            SprzedawcaNazwa = TekstKsef.Skroc(m.SprzedawcaNazwa, MetadaneFakturyKsef.MaksNazwy), Netto = m.Netto, Vat = m.Vat, Brutto = m.Brutto, Waluta = m.Waluta, Rodzaj = m.Rodzaj,
            KodSystemowy = m.KodSystemowy, Skrot = m.Skrot, Samofakturowanie = m.Samofakturowanie, Zalacznik = m.Zalacznik, WykrytoO = teraz,
            Status = StatusFakturyZakupuKsef.Wykryta, StatusPliku = StatusPlikuZakupuKsef.Oczekuje, NastepnaProbaO = teraz,
        };
        if (!NumerPoprawny(m))
        {
            (f.StatusPliku, f.NastepnaProbaO, f.Problem) = (StatusPlikuZakupuKsef.Blad, null, ProblemNumer);
        }

        return f;
    }

    /// <summary>
    /// Pobrany plik jest archiwizowany tylko, gdy jego skrót zgadza się z listą KSeF. Niezgodny nie trafia do bazy, a próba jest powtarzana (transmisja mogła się uszkodzić).
    /// </summary>
    public PlikFakturyZakupuKsef? PrzyjmijPlik(PlikFakturyZakupuKsefId id, byte[] tresc, DateTimeOffset teraz, DateTimeOffset nastepnaProba, int maksProb)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        WymagajOczekujacego();
        if (tresc.Length == 0 || PlikKsef.SkrotPliku(tresc) != Skrot)
        {
            PlikNiedostepny(ProblemSkrot, null, nastepnaProba, maksProb);
            return null;
        }

        (StatusPliku, NastepnaProbaO, Problem, OpisProblemu, Proby) = (StatusPlikuZakupuKsef.Pobrany, null, null, null, 0);
        return new PlikFakturyZakupuKsef(id, TenantId, Id, tresc, teraz);
    }

    /// <summary>Plik ma dobry skrót, ale inny numer faktury albo NIP sprzedawcy niż lista KSeF — nie przyjmujemy go i nie ponawiamy.</summary>
    public void OdrzucPlik(string? opis)
    {
        WymagajOczekujacego();
        (StatusPliku, NastepnaProbaO, Problem, OpisProblemu) = (StatusPlikuZakupuKsef.Blad, null, ProblemTresc, TekstKsef.Skroc(opis, MaksOpisu));
    }

    public void PlikNiedostepny(string problem, string? opis, DateTimeOffset nastepnaProba, int maksProb)
    {
        WymagajOczekujacego();
        Proby++;
        (Problem, OpisProblemu) = (problem, TekstKsef.Skroc(opis, MaksOpisu));
        (StatusPliku, NastepnaProbaO) = Proby >= maksProb ? (StatusPlikuZakupuKsef.Blad, (DateTimeOffset?)null) : (StatusPlikuZakupuKsef.Oczekuje, nastepnaProba);
    }

    public Result PonowPobranie(DateTimeOffset teraz)
    {
        if (StatusPliku != StatusPlikuZakupuKsef.Blad || Problem == ProblemNumer)
        {
            return Error.BusinessRule("ksef.plik_nie_do_ponowienia", "Ponownie pobrać można tylko plik, którego nie udało się pobrać.");
        }

        (StatusPliku, NastepnaProbaO, Proby) = (StatusPlikuZakupuKsef.Oczekuje, teraz, 0);
        return Result.Success();
    }

    public Result MoznaImportowac() =>
        Status == StatusFakturyZakupuKsef.Zaimportowana ? Error.Conflict("ksef.zakup_zaimportowany", "Ta faktura ma już dokument zakupu.")
        : Status == StatusFakturyZakupuKsef.Pominieta ? Error.BusinessRule("ksef.zakup_pominiety", "Faktura jest pominięta — najpierw ją przywróć.")
        : Result.Success();

    public Result Zaimportuj(Guid dokumentId, bool powiazana, Guid? kto, DateTimeOffset teraz)
    {
        if (MoznaImportowac() is { IsFailure: true } blad)
        {
            return blad;
        }

        (Status, DokumentId, Powiazana, RozpatrzylKto, RozpatrzonoO) = (StatusFakturyZakupuKsef.Zaimportowana, dokumentId, powiazana, kto, teraz);
        Raise(new FakturaKsefZaimportowana(TenantId.Value, Id.Value, dokumentId, powiazana));
        return Result.Success();
    }

    public Result Pomin(string? powod, Guid? kto, DateTimeOffset teraz)
    {
        if (MoznaImportowac() is { IsFailure: true } blad)
        {
            return blad;
        }

        if (string.IsNullOrWhiteSpace(powod) || powod.Trim().Length > MaksPowodu)
        {
            return Error.Validation("ksef.zakup_powod", "Podaj powód pominięcia (do 500 znaków).", new Dictionary<string, string[]> { ["powod"] = ["Podaj powód pominięcia (do 500 znaków)."] });
        }

        (Status, Powod, RozpatrzylKto, RozpatrzonoO) = (StatusFakturyZakupuKsef.Pominieta, powod.Trim(), kto, teraz);
        Raise(new FakturaKsefPominieta(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public Result Przywroc()
    {
        if (Status != StatusFakturyZakupuKsef.Pominieta)
        {
            return Error.BusinessRule("ksef.zakup_nie_pominiety", "Przywrócić można tylko pominiętą fakturę.");
        }

        Zwolnij();
        return Result.Success();
    }

    /// <summary>Dokument zakupu usunięto albo anulowano — fakturę można zaimportować ponownie.</summary>
    public void ZwolnijDokument(Guid dokumentId)
    {
        if (Status == StatusFakturyZakupuKsef.Zaimportowana && DokumentId == dokumentId)
        {
            Zwolnij();
        }
    }

    private void Zwolnij()
    {
        (Status, DokumentId, Powiazana, Powod, RozpatrzylKto, RozpatrzonoO) = (StatusFakturyZakupuKsef.Wykryta, null, false, null, null, null);
        Raise(new FakturaKsefPrzywrocona(TenantId.Value, Id.Value));
    }

    /// <summary>Numery 36-znakowe (zgodność z KSeF 1.0) mają inny układ, więc ich sumy nie sprawdzamy. Przy fakturach VAT RR wystawcą jest nabywca.</summary>
    private static bool NumerPoprawny(MetadaneFakturyKsef m) =>
        m.NumerKsef.Length == MetadaneFakturyKsef.MaksNumeruKsef
        || (SharedKernel.Identyfikatory.NumerKsef.Create(m.NumerKsef) is { IsSuccess: true, Value: var n }
            && (n.NipSprzedawcy == m.SprzedawcaNip || m.Rodzaj.EndsWith("Rr", StringComparison.OrdinalIgnoreCase)));

    private void WymagajOczekujacego()
    {
        if (StatusPliku != StatusPlikuZakupuKsef.Oczekuje)
        {
            throw new InvalidOperationException($"Plik faktury nie jest oczekiwany ({StatusPliku}).");
        }
    }
}

/// <summary>Plik XML faktury zakupu dokładnie w postaci pobranej z KSeF. Niezmienny, także w bazie.</summary>
public sealed class PlikFakturyZakupuKsef : Entity<PlikFakturyZakupuKsefId>, ITenantOwned
{
    private PlikFakturyZakupuKsef()
        : base(new PlikFakturyZakupuKsefId(Guid.AllBitsSet))
    {
    }

    internal PlikFakturyZakupuKsef(PlikFakturyZakupuKsefId id, TenantId tenantId, FakturaZakupuKsefId fakturaId, byte[] tresc, DateTimeOffset teraz)
        : base(id)
    {
        (TenantId, FakturaId, Tresc, PobranoO) = (tenantId, fakturaId, tresc, teraz);
        Skrot = PlikKsef.SkrotPliku(tresc);
    }

    public TenantId TenantId { get; private set; }

    public FakturaZakupuKsefId FakturaId { get; private set; }

    public string Skrot { get; private set; } = string.Empty;

    public byte[] Tresc { get; private set; } = [];

    public DateTimeOffset PobranoO { get; private set; }
}
