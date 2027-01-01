using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Rozrachunki;

public readonly record struct PlatnoscId(Guid Value) : IStronglyTypedId;

public enum KierunekPlatnosci
{
    Wplyw = 1,
    Wyplyw = 2,
}

public enum ZrodloPlatnosci
{
    Reczna = 1,

    /// <summary>Z dokumentu, który sam potwierdza zapłatę (faktura zaliczkowa, zakup zapłacony od razu).</summary>
    Dokument = 2,

    /// <summary>Potrącenie wzajemnych należności — bez przepływu pieniędzy.</summary>
    Kompensata = 3,

    /// <summary>Z transakcji wyciągu bankowego (ADR-092).</summary>
    Wyciag = 4,

    /// <summary>Z paczki przelewów oznaczonej jako zrealizowana (ADR-098); transakcja z wyciągu dołącza się do niej, zamiast tworzyć drugą.</summary>
    Paczka = 5,
}

[EventContract("platnosc.registered", 1)]
public sealed record PlatnoscZarejestrowana(Guid TenantId, Guid PlatnoscId, string Kierunek, DateOnly Data, decimal Kwota, string Waluta) : IDomainEvent;

[EventContract("platnosc.cancelled", 1)]
public sealed record PlatnoscAnulowana(Guid TenantId, Guid PlatnoscId) : IDomainEvent;

/// <summary>Zmieniła się kwota płatności przypisana do rozrachunku (przypisanie albo cofnięcie).</summary>
[EventContract("platnosc.allocation_changed", 1)]
public sealed record PrzypisaniePlatnosciZmienione(Guid TenantId, Guid PlatnoscId, Guid RozrachunekId) : IDomainEvent;

/// <summary>Część płatności przypisana do jednego rozrachunku.</summary>
public sealed class AlokacjaPlatnosci : ITenantOwned
{
    private AlokacjaPlatnosci()
    {
    }

    internal AlokacjaPlatnosci(PlatnoscId platnoscId, TenantId tenantId, RozrachunekId rozrachunekId, decimal kwota)
    {
        PlatnoscId = platnoscId;
        TenantId = tenantId;
        RozrachunekId = rozrachunekId;
        Kwota = kwota;
    }

    public PlatnoscId PlatnoscId { get; private set; }

    public TenantId TenantId { get; private set; }

    public RozrachunekId RozrachunekId { get; private set; }

    public decimal Kwota { get; private set; }

    internal void Dodaj(decimal kwota) => Kwota += kwota;
}

public sealed record DanePlatnosci(
    KierunekPlatnosci Kierunek, DateOnly Data, decimal Kwota, string Waluta, string Forma, Guid? KontrahentId, string? KontrahentNazwa, string? Opis, ZrodloPlatnosci Zrodlo,
    Guid? KompensataId = null, decimal? Kurs = null);

/// <summary>
/// Płatność (ADR-033): fakt zapłaty z dnia, przypisany w całości lub części do rozrachunków. Kwoty i daty nie zmienia się — pomyłkę anuluje się i rejestruje na nowo.
/// </summary>
public sealed class Platnosc : AggregateRoot<PlatnoscId>, ITenantOwned
{
    public const int MaksymalnaDlugoscOpisu = 300;
    public const int MaksymalnaDlugoscFormy = 32;
    public const int MiejscaKursu = 6;
    public const decimal MaksymalnyKurs = 1_000_000m;
    private const string Krajowa = "PLN";

    private readonly List<AlokacjaPlatnosci> _alokacje = [];

    private Platnosc()
        : base(new PlatnoscId(Guid.AllBitsSet))
    {
    }

    private Platnosc(PlatnoscId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public KierunekPlatnosci Kierunek { get; private set; }

    public ZrodloPlatnosci Zrodlo { get; private set; }

    public DateOnly Data { get; private set; }

    public decimal Kwota { get; private set; }

    public string Waluta { get; private set; } = "PLN";

    /// <summary>Kurs faktycznie zastosowany, np. przez bank przy przewalutowaniu; bez niego obowiązuje średni kurs NBP (art. 24c ust. 4 ustawy o PIT).</summary>
    public decimal? Kurs { get; private set; }

    public string Forma { get; private set; } = string.Empty;

    public Guid? KontrahentId { get; private set; }

    public string? KontrahentNazwa { get; private set; }

    public string? Opis { get; private set; }

    /// <summary>Wspólny identyfikator obu stron potrącenia.</summary>
    public Guid? KompensataId { get; private set; }

    public bool Anulowana { get; private set; }

    public string? PowodAnulowania { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public IReadOnlyList<AlokacjaPlatnosci> Alokacje => _alokacje;

    /// <summary>Suma przypisań; zapisana, żeby równoległe przypisania tej samej płatności kończyły się konfliktem.</summary>
    public decimal Rozliczono { get; private set; }

    public decimal Nierozliczono => Anulowana ? 0m : Kwota - Rozliczono;

    public static Result<Platnosc> Zarejestruj(PlatnoscId id, TenantId tenantId, DanePlatnosci dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var bledy = new Dictionary<string, string[]>();
        if (dane.Kwota is <= 0m or > Rozrachunek.MaksymalnaKwota || decimal.Round(dane.Kwota, 2) != dane.Kwota)
        {
            bledy["kwota"] = ["Kwota musi być dodatnia i mieć najwyżej 2 miejsca po przecinku."];
        }

        if (dane.Waluta is not { Length: 3 })
        {
            bledy["waluta"] = ["Waluta to trzyliterowy kod."];
        }

        if (dane.Kurs is { } kurs && (string.Equals(dane.Waluta, Krajowa, StringComparison.OrdinalIgnoreCase) || kurs is <= 0m or > MaksymalnyKurs || decimal.Round(kurs, MiejscaKursu) != kurs))
        {
            bledy["kurs"] = [$"Kurs podaje się tylko dla waluty obcej: dodatni, najwyżej {MiejscaKursu} miejsc po przecinku."];
        }

        if (dane.Opis?.Length > MaksymalnaDlugoscOpisu)
        {
            bledy["opis"] = [$"Opis ma najwyżej {MaksymalnaDlugoscOpisu} znaków."];
        }

        if (dane.KontrahentNazwa?.Length > Rozrachunek.MaksymalnaDlugoscNazwy)
        {
            bledy["kontrahentNazwa"] = [$"Nazwa ma najwyżej {Rozrachunek.MaksymalnaDlugoscNazwy} znaków."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("platnosc.nieprawidlowa", "Dane płatności są nieprawidłowe.", bledy);
        }

        var p = new Platnosc(id)
        {
            TenantId = tenantId, Kierunek = dane.Kierunek, Zrodlo = dane.Zrodlo, Data = dane.Data, Kwota = dane.Kwota, Waluta = dane.Waluta.ToUpperInvariant(), Forma = dane.Forma,
            KontrahentId = dane.KontrahentId, KontrahentNazwa = string.IsNullOrWhiteSpace(dane.KontrahentNazwa) ? null : dane.KontrahentNazwa.Trim(),
            Opis = string.IsNullOrWhiteSpace(dane.Opis) ? null : dane.Opis.Trim(), KompensataId = dane.KompensataId, Kurs = dane.Kurs, UtworzonoO = teraz,
        };
        p.Raise(new PlatnoscZarejestrowana(tenantId.Value, id.Value, p.Kierunek.ToString(), p.Data, p.Kwota, p.Waluta));
        return p;
    }

    /// <summary>Przypisuje część płatności do rozrachunku i zmienia jego saldo w tej samej operacji.</summary>
    public Result Przypisz(Rozrachunek rozrachunek, decimal kwota)
    {
        ArgumentNullException.ThrowIfNull(rozrachunek);
        if (Anulowana)
        {
            return Error.BusinessRule("platnosc.anulowana", "Płatność jest anulowana.");
        }

        if (kwota <= 0m || decimal.Round(kwota, 2) != kwota)
        {
            return Error.Validation("platnosc.kwota_przypisania", "Przypisywana kwota musi być dodatnia i mieć najwyżej 2 miejsca po przecinku.");
        }

        if (rozrachunek.Waluta != Waluta)
        {
            return Error.BusinessRule("platnosc.inna_waluta", "Płatność i rozrachunek mają różne waluty.");
        }

        if (kwota > Nierozliczono)
        {
            return Error.BusinessRule("platnosc.za_malo", "Płatność ma mniej wolnych środków.").WithArgs(("wolne", Nierozliczono));
        }

        var wynik = rozrachunek.Rozlicz(Kierunek, kwota, Data);
        if (wynik.IsFailure)
        {
            return wynik;
        }

        Rozliczono += kwota;
        if (_alokacje.Find(a => a.RozrachunekId == rozrachunek.Id) is { } istniejaca)
        {
            istniejaca.Dodaj(kwota);
        }
        else
        {
            _alokacje.Add(new AlokacjaPlatnosci(Id, TenantId, rozrachunek.Id, kwota));
        }

        Raise(new PrzypisaniePlatnosciZmienione(TenantId.Value, Id.Value, rozrachunek.Id.Value));
        return Result.Success();
    }

    public Result Cofnij(Rozrachunek rozrachunek)
    {
        ArgumentNullException.ThrowIfNull(rozrachunek);
        if (KompensataId is not null)
        {
            return Error.BusinessRule("platnosc.kompensata", "Potrącenie cofa się w całości — anuluj je.");
        }

        return Zwolnij(rozrachunek);
    }

    /// <summary>Anuluje płatność; <paramref name="rozrachunki"/> to wszystkie rozrachunki, do których była przypisana.</summary>
    public Result Anuluj(IReadOnlyCollection<Rozrachunek> rozrachunki, string powod)
    {
        ArgumentNullException.ThrowIfNull(rozrachunki);
        if (Anulowana)
        {
            return Error.BusinessRule("platnosc.anulowana", "Płatność jest anulowana.");
        }

        if (string.IsNullOrWhiteSpace(powod) || powod.Length > MaksymalnaDlugoscOpisu)
        {
            return Error.Validation("platnosc.powod", "Podaj powód anulowania.", new Dictionary<string, string[]> { ["powod"] = [$"Powód jest wymagany (do {MaksymalnaDlugoscOpisu} znaków)."] });
        }

        foreach (var alokacja in _alokacje.ToList())
        {
            var wynik = Zwolnij(rozrachunki.First(r => r.Id == alokacja.RozrachunekId));
            if (wynik.IsFailure)
            {
                return wynik;
            }
        }

        Anulowana = true;
        PowodAnulowania = powod.Trim();
        Raise(new PlatnoscAnulowana(TenantId.Value, Id.Value));
        return Result.Success();
    }

    private Result Zwolnij(Rozrachunek rozrachunek)
    {
        if (_alokacje.Find(a => a.RozrachunekId == rozrachunek.Id) is not { } alokacja)
        {
            return Error.NotFound("platnosc.brak_przypisania", "Płatność nie jest przypisana do tego rozrachunku.");
        }

        _alokacje.Remove(alokacja);
        Rozliczono -= alokacja.Kwota;
        rozrachunek.Cofnij(Kierunek, alokacja.Kwota, Data);
        Raise(new PrzypisaniePlatnosciZmienione(TenantId.Value, Id.Value, rozrachunek.Id.Value));
        return Result.Success();
    }
}
