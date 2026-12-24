using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Pojazdy;

public readonly record struct PrzejazdId(Guid Value) : IStronglyTypedId;

/// <summary>Dane wpisu. <paramref name="Udostepnienie"/> — pojazd wydano osobie niebędącej pracownikiem; wtedy liczą się stany licznika przy wydaniu i zwrocie, a trasa jest zbędna.</summary>
public sealed record DanePrzejazdu(
    DateOnly Data, string? Cel, string? Trasa, int? Km, string? Kierowca, bool Udostepnienie = false, int? LicznikWydania = null, int? LicznikZwrotu = null);

/// <summary>Wpis ewidencji przebiegu pojazdu (art. 86a ust. 7 pkt 4 i ust. 8 ustawy o VAT). Kolejny numer wynika z daty i kolejności dodania.</summary>
public sealed class Przejazd : AggregateRoot<PrzejazdId>, ITenantOwned
{
    public const int MaksymalnaDlugoscCelu = 200;
    public const int MaksymalnaDlugoscTrasy = 300;
    public const int MaksymalnaDlugoscKierowcy = 120;
    public const int MaksymalnaLiczbaKm = 100_000;

    private Przejazd()
        : base(new PrzejazdId(Guid.AllBitsSet))
    {
    }

    private Przejazd(PrzejazdId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public PojazdId PojazdId { get; private set; }

    public DateOnly Data { get; private set; }

    public string Cel { get; private set; } = string.Empty;

    public string? Trasa { get; private set; }

    public int Km { get; private set; }

    public string Kierowca { get; private set; } = string.Empty;

    public bool Udostepnienie { get; private set; }

    public int? LicznikWydania { get; private set; }

    public int? LicznikZwrotu { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<Przejazd> Utworz(PrzejazdId id, Pojazd pojazd, DanePrzejazdu dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(pojazd);
        var przejazd = new Przejazd(id) { TenantId = pojazd.TenantId, PojazdId = pojazd.Id, UtworzonoO = teraz };
        var wynik = przejazd.Ustaw(pojazd, dane);
        return wynik.IsFailure ? wynik.Error : przejazd;
    }

    public Result Zmien(Pojazd pojazd, DanePrzejazdu dane)
    {
        ArgumentNullException.ThrowIfNull(pojazd);
        var mozna = pojazd.MoznaZmienicWpis(Data);
        return mozna.IsFailure ? mozna : Ustaw(pojazd, dane);
    }

    private Result Ustaw(Pojazd pojazd, DanePrzejazdu d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var mozna = pojazd.MoznaZmienicWpis(d.Data);
        if (mozna.IsFailure)
        {
            return mozna;
        }

        var bledy = new Dictionary<string, string[]>();
        var (cel, trasa, kierowca) = (d.Cel?.Trim() ?? string.Empty, d.Trasa?.Trim() ?? string.Empty, d.Kierowca?.Trim() ?? string.Empty);
        if (cel.Length is 0 or > MaksymalnaDlugoscCelu)
        {
            bledy["cel"] = [$"Cel wyjazdu jest wymagany (do {MaksymalnaDlugoscCelu} znaków)."];
        }

        if (trasa.Length > MaksymalnaDlugoscTrasy || (trasa.Length == 0 && !d.Udostepnienie))
        {
            bledy["trasa"] = [$"Trasa (skąd – dokąd) jest wymagana (do {MaksymalnaDlugoscTrasy} znaków)."];
        }

        if (kierowca.Length is 0 or > MaksymalnaDlugoscKierowcy)
        {
            bledy["kierowca"] = [$"Imię i nazwisko kierującego są wymagane (do {MaksymalnaDlugoscKierowcy} znaków)."];
        }

        var km = d.Km;
        if (d.Udostepnienie)
        {
            if (d.LicznikWydania is null or < 0 or > Pojazd.MaksymalnyLicznik)
            {
                bledy["licznikWydania"] = ["Podaj stan licznika przy wydaniu pojazdu."];
            }

            if (d.LicznikZwrotu is null or > Pojazd.MaksymalnyLicznik || d.LicznikZwrotu < d.LicznikWydania)
            {
                bledy["licznikZwrotu"] = ["Podaj stan licznika przy zwrocie, nie mniejszy niż przy wydaniu."];
            }

            km = d.LicznikZwrotu - d.LicznikWydania;
        }

        if (km is null or < 1 or > MaksymalnaLiczbaKm && !bledy.ContainsKey("licznikWydania") && !bledy.ContainsKey("licznikZwrotu"))
        {
            bledy[d.Udostepnienie ? "licznikZwrotu" : "km"] = [$"Liczba kilometrów: od 1 do {MaksymalnaLiczbaKm}."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("przejazd.niepoprawny", "Wpis ewidencji przebiegu jest niepoprawny.", bledy);
        }

        Data = d.Data;
        Cel = cel;
        Trasa = trasa.Length == 0 ? null : trasa;
        Km = km!.Value;
        Kierowca = kierowca;
        Udostepnienie = d.Udostepnienie;
        LicznikWydania = d.Udostepnienie ? d.LicznikWydania : null;
        LicznikZwrotu = d.Udostepnienie ? d.LicznikZwrotu : null;
        return Result.Success();
    }
}
