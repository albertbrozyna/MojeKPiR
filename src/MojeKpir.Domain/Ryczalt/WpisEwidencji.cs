using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ryczalt;

public readonly record struct WpisEwidencjiId(Guid Value) : IStronglyTypedId;

[EventContract("ryczalt.entry_posted", 1)]
public sealed record WpisEwidencjiZaksiegowany(Guid TenantId, Guid WpisId, int Rok, int Lp, decimal Razem) : IDomainEvent;

public enum StatusWpisuEwidencji
{
    Roboczy = 1,
    Zaksiegowany = 2,
}

public enum RodzajWpisuEwidencji
{
    Zwykly = 1,

    /// <summary>Zapis odwracający kwoty zaksięgowanego zapisu (ze znakiem minus).</summary>
    Storno = 2,
}

/// <summary>
/// Dane zapisu ewidencji przychodów; <paramref name="Kwoty"/> w PLN wg kodów stawek z reguły <c>pit.ryczalt</c>. <paramref name="Zbiorczy"/> — dowód wewnętrzny
/// albo raport fiskalny, bez danych kontrahenta.
/// </summary>
public sealed record DaneWpisuEwidencji(
    DateOnly DataPrzychodu, string? NumerDowodu, IReadOnlyDictionary<string, decimal>? Kwoty, bool Zbiorczy = false, string? NumerKsef = null, string? KodKraju = null,
    string? IdentyfikatorKontrahenta = null, string? Uwagi = null);

/// <summary>
/// Zapis ewidencji przychodów (ADR-038). Szkic można zmieniać i usuwać; po zaksięgowaniu dostaje liczbę porządkową roku, dzień wpisu i kwoty rozbite na kolumny
/// wzoru, i jest niezmienny — pomyłkę odwraca storno.
/// </summary>
public sealed class WpisEwidencji : AggregateRoot<WpisEwidencjiId>, ITenantOwned
{
    public const int MaksymalnaDlugoscNumeru = 256;
    public const int MaksymalnaDlugoscNumeruKsef = 64;
    public const int MaksymalnaDlugoscIdentyfikatora = 32;
    public const int MaksymalnaDlugoscUwag = 500;
    public const int MaksymalnaDlugoscUzasadnienia = 500;
    public const decimal MaksymalnaKwota = 999_999_999_999.99m;

    private Dictionary<string, decimal> _kwoty = [];
    private Dictionary<string, decimal> _kolumny = [];

    private WpisEwidencji()
        : base(new WpisEwidencjiId(Guid.AllBitsSet))
    {
    }

    private WpisEwidencji(WpisEwidencjiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public StatusWpisuEwidencji Status { get; private set; }

    public RodzajWpisuEwidencji Rodzaj { get; private set; }

    public DateOnly DataPrzychodu { get; private set; }

    /// <summary>Dzień wpisu do ewidencji (kol. 2) — dzień zaksięgowania.</summary>
    public DateOnly? DataWpisu { get; private set; }

    public int Rok { get; private set; }

    public int Miesiac { get; private set; }

    public int? Lp { get; private set; }

    public string NumerDowodu { get; private set; } = string.Empty;

    public string? NumerKsef { get; private set; }

    public string? KodKraju { get; private set; }

    public string? IdentyfikatorKontrahenta { get; private set; }

    public bool Zbiorczy { get; private set; }

    /// <summary>Kwoty wg kodów stawek; zera pominięte.</summary>
    public IReadOnlyDictionary<string, decimal> Kwoty => _kwoty;

    /// <summary>Kwoty wg stóp procentowych, czyli kolumn wzoru (klucz np. <c>12.5</c>); puste przed zaksięgowaniem.</summary>
    public IReadOnlyDictionary<string, decimal> Kolumny => _kolumny;

    public decimal Razem { get; private set; }

    public string? Uwagi { get; private set; }

    public Guid? PowiazanyWpisId { get; private set; }

    public string? Uzasadnienie { get; private set; }

    public Guid? DokumentZrodlowyId { get; private set; }

    public string? RegulaZrodlowa { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? ZaksiegowanoO { get; private set; }

    public static Result<WpisEwidencji> Utworz(
        WpisEwidencjiId id, TenantId tenantId, DaneWpisuEwidencji dane, IReadOnlyList<StawkaRyczaltu> stawki, DateTimeOffset teraz, Guid? dokumentId = null, string? regula = null)
    {
        var wpis = new WpisEwidencji(id)
        {
            TenantId = tenantId, Status = StatusWpisuEwidencji.Roboczy, Rodzaj = RodzajWpisuEwidencji.Zwykly, UtworzonoO = teraz, DokumentZrodlowyId = dokumentId, RegulaZrodlowa = regula,
        };
        var wynik = wpis.Ustaw(dane, stawki);
        return wynik.IsFailure ? wynik.Error : wpis;
    }

    public Result Zmien(DaneWpisuEwidencji dane, IReadOnlyList<StawkaRyczaltu> stawki)
    {
        var mozna = MoznaZmienic();
        return mozna.IsFailure ? mozna : Ustaw(dane, stawki);
    }

    public Result MoznaZmienic() => Status == StatusWpisuEwidencji.Roboczy
        ? Result.Success()
        : Error.BusinessRule("ryczalt.wpis_zaksiegowany", "Zapis jest zaksięgowany — nie można go zmienić ani usunąć, tylko wystornować.");

    /// <summary><paramref name="dotychczas"/> — kwoty roku wg kodów stawek w zapisach o niższej liczbie porządkowej.</summary>
    public Result Zaksieguj(int lp, DateOnly dzis, IReadOnlyDictionary<string, decimal> dotychczas, IReadOnlyList<StawkaRyczaltu> stawki, DateTimeOffset teraz)
    {
        var mozna = MoznaZmienic();
        if (mozna.IsFailure)
        {
            return mozna;
        }

        if (DataPrzychodu > dzis)
        {
            return Error.BusinessRule("ryczalt.data_przyszla", "Nie można zaksięgować przychodu z przyszłą datą.");
        }

        Status = StatusWpisuEwidencji.Zaksiegowany;
        Lp = lp;
        DataWpisu = dzis;
        ZaksiegowanoO = teraz;
        _kolumny = new(StopyRyczaltu.Kolumny(stawki, dotychczas, _kwoty));
        Raise(new WpisEwidencjiZaksiegowany(TenantId.Value, Id.Value, Rok, lp, Razem));
        return Result.Success();
    }

    /// <summary>Szkic storna z datą <paramref name="data"/>; księguje go wywołujący przez <see cref="Zaksieguj"/>.</summary>
    public static Result<WpisEwidencji> Storno(WpisEwidencjiId id, WpisEwidencji oryginal, DateOnly data, string? uzasadnienie, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(oryginal);
        if (oryginal.Status != StatusWpisuEwidencji.Zaksiegowany)
        {
            return Error.BusinessRule("ryczalt.wpis_roboczy", "Storno dotyczy tylko zaksięgowanego zapisu — szkic można poprawić albo usunąć.");
        }

        if (oryginal.Rodzaj == RodzajWpisuEwidencji.Storno)
        {
            return Error.BusinessRule("ryczalt.storno_storna", "Storna nie można wystornować — wprowadź nowy zapis.");
        }

        var bledy = new Dictionary<string, string[]>();
        if (data < oryginal.DataPrzychodu)
        {
            bledy["data"] = ["Data storna nie może być wcześniejsza niż data przychodu."];
        }

        var tekst = uzasadnienie?.Trim();
        if (tekst is not { Length: >= 5 and <= MaksymalnaDlugoscUzasadnienia })
        {
            bledy["uzasadnienie"] = [$"Podaj uzasadnienie (5–{MaksymalnaDlugoscUzasadnienia} znaków)."];
        }

        if (bledy.Count > 0)
        {
            return Bledne(bledy);
        }

        return new WpisEwidencji(id)
        {
            TenantId = oryginal.TenantId, Status = StatusWpisuEwidencji.Roboczy, Rodzaj = RodzajWpisuEwidencji.Storno, DataPrzychodu = data, Rok = data.Year, Miesiac = data.Month,
            NumerDowodu = oryginal.NumerDowodu, NumerKsef = oryginal.NumerKsef, KodKraju = oryginal.KodKraju, IdentyfikatorKontrahenta = oryginal.IdentyfikatorKontrahenta,
            Zbiorczy = oryginal.Zbiorczy, _kwoty = oryginal._kwoty.ToDictionary(k => k.Key, k => -k.Value), Razem = -oryginal.Razem, Uwagi = $"Storno poz. {oryginal.Lp}/{oryginal.Rok}",
            PowiazanyWpisId = oryginal.Id.Value, Uzasadnienie = tekst, UtworzonoO = teraz,
        };
    }

    private static Error Bledne(Dictionary<string, string[]> bledy) => Error.Validation("ryczalt.wpis_niepoprawny", "Dane zapisu są niepoprawne.", bledy);

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private Result Ustaw(DaneWpisuEwidencji dane, IReadOnlyList<StawkaRyczaltu> stawki)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(stawki);
        var bledy = new Dictionary<string, string[]>();
        if (dane.DataPrzychodu.Year is < 2000 or > 2200)
        {
            bledy["dataPrzychodu"] = ["Podaj datę z lat 2000–2200."];
        }

        var numer = Pusty(dane.NumerDowodu);
        if (numer is null || numer.Length > MaksymalnaDlugoscNumeru)
        {
            bledy["numerDowodu"] = [$"Podaj numer dowodu (najwyżej {MaksymalnaDlugoscNumeru} znaków)."];
        }

        var ksef = Pusty(dane.NumerKsef);
        if (ksef?.Length > MaksymalnaDlugoscNumeruKsef)
        {
            bledy["numerKsef"] = [$"Najwyżej {MaksymalnaDlugoscNumeruKsef} znaków."];
        }

        var kraj = Pusty(dane.KodKraju)?.ToUpperInvariant();
        if (kraj is not null && (kraj.Length != 2 || !kraj.All(char.IsAsciiLetterUpper)))
        {
            bledy["kodKraju"] = ["Dwuliterowy kod kraju."];
        }

        var identyfikator = Pusty(dane.IdentyfikatorKontrahenta);
        if (identyfikator?.Length > MaksymalnaDlugoscIdentyfikatora)
        {
            bledy["identyfikatorKontrahenta"] = [$"Najwyżej {MaksymalnaDlugoscIdentyfikatora} znaki."];
        }
        else if (dane.Zbiorczy && identyfikator is not null)
        {
            bledy["identyfikatorKontrahenta"] = ["Dowód zbiorczy nie ma kontrahenta."];
        }

        var uwagi = Pusty(dane.Uwagi);
        if (uwagi?.Length > MaksymalnaDlugoscUwag)
        {
            bledy["uwagi"] = [$"Najwyżej {MaksymalnaDlugoscUwag} znaków."];
        }

        var kwoty = (dane.Kwoty ?? new Dictionary<string, decimal>()).Where(k => k.Value != 0m).ToDictionary(k => k.Key, k => k.Value);
        foreach (var (kod, kwota) in kwoty)
        {
            if (stawki.All(s => s.Kod != kod))
            {
                bledy[$"kwoty.{kod}"] = ["Nieznana stawka ryczałtu w tym roku."];
            }
            else if (Math.Abs(kwota) > MaksymalnaKwota || decimal.Round(kwota, 2) != kwota)
            {
                bledy[$"kwoty.{kod}"] = ["Kwota z dokładnością do groszy."];
            }
        }

        if (kwoty.Count == 0)
        {
            bledy["kwoty"] = ["Podaj przychód przynajmniej przy jednej stawce."];
        }

        if (bledy.Count > 0)
        {
            return Bledne(bledy);
        }

        DataPrzychodu = dane.DataPrzychodu;
        Rok = dane.DataPrzychodu.Year;
        Miesiac = dane.DataPrzychodu.Month;
        NumerDowodu = numer!;
        NumerKsef = ksef;
        KodKraju = identyfikator is null ? null : kraj;
        IdentyfikatorKontrahenta = identyfikator;
        Zbiorczy = dane.Zbiorczy;
        Uwagi = uwagi;
        _kwoty = kwoty;
        Razem = kwoty.Values.Sum();
        return Result.Success();
    }
}
