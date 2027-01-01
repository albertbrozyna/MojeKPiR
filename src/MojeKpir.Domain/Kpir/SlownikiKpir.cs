using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

/// <summary>Pozycja słownika z danych reguł: kod (stabilny), jednostka redakcyjna przepisu, z którego wynika.</summary>
public interface IPozycjaSlownikaKpir
{
    string Kod { get; }

    string Jednostka { get; }
}

/// <summary>Dopuszczalna podstawa sporządzenia dowodu wewnętrznego (zamknięta lista z rozporządzenia; reguła <c>kpir.podstawy_dowodu_wewnetrznego</c>).</summary>
public sealed record PodstawaDowoduWewnetrznego(string Kod, string Jednostka, IReadOnlyList<string>? WymaganePola = null) : IPozycjaSlownikaKpir;

/// <summary>Przyczyna sporządzenia spisu z natury (reguła <c>kpir.przyczyny_spisu_z_natury</c>).</summary>
public sealed record PrzyczynaSpisuZNatury(string Kod, string Jednostka) : IPozycjaSlownikaKpir;

/// <summary>Dzień roku, na który sporządza się spis z danej przyczyny (reguła <c>kpir.dni_spisu_z_natury</c>).</summary>
public sealed record DzienSpisuZNatury(string Kod, int Miesiac, int Dzien, string Jednostka) : IPozycjaSlownikaKpir
{
    public bool Zgodny(DateOnly data) => data.Month == Miesiac && data.Day == Dzien;
}

public enum RodzajTerminuZapisuKpir
{
    /// <summary>Do wskazanego dnia miesiąca następującego po miesiącu zdarzenia.</summary>
    DzienMiesiacaNastepnego,

    /// <summary>Raz dziennie po zakończeniu dnia, nie później niż przed rozpoczęciem działalności w dniu następnym.</summary>
    PoZakonczeniuDnia,
}

/// <summary>Termin dokonania zapisu w księdze dla rodzaju dowodu (reguła <c>kpir.terminy_zapisow</c>).</summary>
public sealed record TerminZapisuKpir(string Kod, RodzajTerminuZapisuKpir Rodzaj, int? Dzien, string Jednostka) : IPozycjaSlownikaKpir;

public static class SlownikKpir
{
    /// <summary>Niepusty słownik z unikalnymi kodami i wskazaną jednostką przepisu; terminy „do dnia” mają dzień 1–28.</summary>
    public static Result Waliduj<T>(IReadOnlyList<T>? pozycje)
        where T : IPozycjaSlownikaKpir
    {
        if (pozycje is null || pozycje.Count == 0)
        {
            return Error.Validation("kpir.slownik_niepoprawny", "Słownik nie może być pusty.");
        }

        if (pozycje.Any(p => string.IsNullOrWhiteSpace(p.Kod) || string.IsNullOrWhiteSpace(p.Jednostka)))
        {
            return Error.Validation("kpir.slownik_niepoprawny", "Każda pozycja słownika musi mieć kod i podstawę prawną.");
        }

        if (pozycje.Select(p => p.Kod).Distinct(StringComparer.Ordinal).Count() != pozycje.Count)
        {
            return Error.Validation("kpir.slownik_niepoprawny", "Kody pozycji słownika muszą być unikalne.");
        }

        var zlyTermin = pozycje.OfType<TerminZapisuKpir>().Any(t =>
            t.Rodzaj == RodzajTerminuZapisuKpir.DzienMiesiacaNastepnego ? t.Dzien is not (>= 1 and <= 28) : t.Dzien is not null);
        return zlyTermin
            ? Error.Validation("kpir.slownik_niepoprawny", "Termin „do dnia miesiąca następnego” wymaga dnia 1–28; inne rodzaje terminu nie mają dnia.")
            : Result.Success();
    }
}
