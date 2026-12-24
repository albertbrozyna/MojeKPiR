using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Wyciagi;

public readonly record struct DopasowanieTransakcjiId(Guid Value) : IStronglyTypedId;

public readonly record struct UstawieniaParowaniaId(Guid Value) : IStronglyTypedId;

public enum StanTransakcji
{
    Nowa = 1,
    Dopasowana = 2,
    Zignorowana = 3,
}

public enum SposobDopasowania
{
    Reczne = 1,

    /// <summary>Użytkownik przyjął propozycję programu.</summary>
    Propozycja = 2,

    /// <summary>Program przyjął jednoznaczną propozycję, bo firma włączyła auto-akceptację.</summary>
    Automatyczne = 3,
}

[EventContract("wyciagi.transaction-matched", 1)]
public sealed record TransakcjaDopasowana(Guid TenantId, Guid TransakcjaId, string Cel) : IDomainEvent;

[EventContract("wyciagi.transaction-released", 1)]
public sealed record TransakcjaZwolniona(Guid TenantId, Guid TransakcjaId) : IDomainEvent;

public static class BledyParowania
{
    public static readonly Error JuzDopasowana = Error.BusinessRule("wyciagi.juz_dopasowana", "Transakcja jest już dopasowana — najpierw cofnij dopasowanie.");
    public static readonly Error Niedopasowana = Error.BusinessRule("wyciagi.niedopasowana", "Transakcja nie jest dopasowana ani pominięta.");
}

/// <summary>Jeden powód, dla którego program zaproponował dopasowanie: kod (tłumaczony), udział w pewności i wartość do pokazania.</summary>
public sealed record UzasadnienieDopasowania(string Kod, decimal Sila, string? Wartosc = null);

/// <summary>
/// Powiązanie transakcji z zapisem w systemie (ADR-092): płatnością, wpłatą do ZUS, na podatek… Cofnięte dopasowanie zostaje jako ślad; obowiązuje najwyżej jedno.
/// </summary>
public sealed class DopasowanieTransakcji : AggregateRoot<DopasowanieTransakcjiId>, ITenantOwned
{
    public const int MaksymalnaDlugoscCelu = 40;
    public const int MaksymalnaDlugoscOkresu = 10;

    private List<UzasadnienieDopasowania> _uzasadnienia = [];

    private DopasowanieTransakcji()
        : base(new DopasowanieTransakcjiId(Guid.AllBitsSet))
    {
    }

    private DopasowanieTransakcji(DopasowanieTransakcjiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public TransakcjaBankowaId TransakcjaId { get; private set; }

    /// <summary>Kod celu z rejestru celów (rozrachunki, zus, pit…).</summary>
    public string Cel { get; private set; } = string.Empty;

    /// <summary>Zapis w module celu; <c>null</c>, gdy cel nie prowadzi ewidencji wpłat.</summary>
    public Guid? ZapisId { get; private set; }

    /// <summary>Zapis powstał z tego dopasowania, więc cofnięcie go usuwa; istniejący wcześniej tylko się odłącza.</summary>
    public bool ZapisUtworzony { get; private set; }

    public string? Okres { get; private set; }

    public SposobDopasowania Sposob { get; private set; }

    public decimal? Pewnosc { get; private set; }

    public IReadOnlyList<UzasadnienieDopasowania> Uzasadnienia => _uzasadnienia;

    public DateTimeOffset UtworzonoO { get; private set; }

    public Guid? UtworzylId { get; private set; }

    public DateTimeOffset? CofnietoO { get; private set; }

    public Guid? CofnalId { get; private set; }

    public static DopasowanieTransakcji Utworz(
        DopasowanieTransakcjiId id, TransakcjaBankowa transakcja, string cel, Guid? zapisId, bool zapisUtworzony, string? okres, SposobDopasowania sposob, decimal? pewnosc,
        IEnumerable<UzasadnienieDopasowania> uzasadnienia, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(transakcja);
        return new DopasowanieTransakcji(id)
        {
            TenantId = transakcja.TenantId, TransakcjaId = transakcja.Id, Cel = cel, ZapisId = zapisId, ZapisUtworzony = zapisUtworzony, Okres = okres, Sposob = sposob, Pewnosc = pewnosc,
            _uzasadnienia = [.. uzasadnienia], UtworzylId = uzytkownik, UtworzonoO = teraz,
        };
    }

    public void Cofnij(Guid? uzytkownik, DateTimeOffset teraz)
    {
        CofnietoO ??= teraz;
        CofnalId ??= uzytkownik;
    }
}

/// <summary>
/// Jak firma paruje transakcje. <see cref="Wagi"/> — ile znaczy każdy powód (0 wyłącza regułę); <see cref="Rozpoznawanie"/> — po czym poznać przelew do ZUS czy urzędu:
/// początki numerów rachunków (bez cyfr kontrolnych) i słowa z tytułu, oddzielone przecinkami. Brak wpisu oznacza wartość domyślną z rejestru.
/// </summary>
public sealed record DaneUstawienParowania
{
    /// <summary>Od tej pewności propozycja jest „pewna”.</summary>
    public decimal Prog { get; init; } = 0.9m;

    /// <summary>Poniżej tej pewności propozycja nie jest pokazywana.</summary>
    public decimal Minimum { get; init; } = 0.3m;

    public bool AutoAkceptacja { get; init; }

    public int TolerancjaDni { get; init; } = 7;

    public IReadOnlyDictionary<string, decimal> Wagi { get; init; } = new Dictionary<string, decimal>();

    public IReadOnlyDictionary<string, string> Rozpoznawanie { get; init; } = new Dictionary<string, string>();
}

public sealed class UstawieniaParowania : AggregateRoot<UstawieniaParowaniaId>, ITenantOwned
{
    public const int MaksymalnaTolerancjaDni = 90;
    public const int MaksymalnaDlugoscRozpoznawania = 500;

    private UstawieniaParowania()
        : base(new UstawieniaParowaniaId(Guid.AllBitsSet))
    {
    }

    private UstawieniaParowania(UstawieniaParowaniaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DaneUstawienParowania Dane { get; private set; } = new();

    public static Result<UstawieniaParowania> Utworz(UstawieniaParowaniaId id, TenantId tenantId, DaneUstawienParowania dane)
    {
        var u = new UstawieniaParowania(id) { TenantId = tenantId };
        var wynik = u.Zmien(dane);
        return wynik.IsFailure ? wynik.Error : u;
    }

    public Result Zmien(DaneUstawienParowania dane)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var bledy = new Dictionary<string, string[]>();
        if (dane.Prog is < 0.5m or > 1m)
        {
            bledy["prog"] = ["Podaj wartość od 0,5 do 1."];
        }

        if (dane.Minimum < 0m || dane.Minimum > dane.Prog)
        {
            bledy["minimum"] = ["Podaj wartość od 0 do progu pewności."];
        }

        if (dane.TolerancjaDni is < 0 or > MaksymalnaTolerancjaDni)
        {
            bledy["tolerancjaDni"] = [$"Podaj liczbę dni od 0 do {MaksymalnaTolerancjaDni}."];
        }

        foreach (var (kod, waga) in dane.Wagi)
        {
            if (waga is < 0m or > 1m)
            {
                bledy[$"wagi.{kod}"] = ["Podaj wartość od 0 do 1."];
            }
        }

        foreach (var (cel, wzorce) in dane.Rozpoznawanie)
        {
            if (wzorce is null || wzorce.Length > MaksymalnaDlugoscRozpoznawania)
            {
                bledy[$"rozpoznawanie.{cel}"] = [$"Najwyżej {MaksymalnaDlugoscRozpoznawania} znaków."];
            }
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("wyciagi.ustawienia_niepoprawne", "Ustawienia parowania są nieprawidłowe.", bledy);
        }

        Dane = dane;
        return Result.Success();
    }
}
