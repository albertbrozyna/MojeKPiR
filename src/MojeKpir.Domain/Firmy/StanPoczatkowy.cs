using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Firmy;

public enum StatusStanuPoczatkowego
{
    Roboczy = 1,
    Zatwierdzony = 2,
}

/// <summary>Strata z lat ubiegłych: rok, kwota straty i kwota już odliczona.</summary>
public sealed record StrataZLatUbieglych(int Rok, decimal Kwota, decimal Odliczono);

/// <summary>Wartości narastające do dnia wejścia do systemu (wszystkie kwoty w PLN). Po zatwierdzeniu zmiana tylko korektą z uzasadnieniem.</summary>
public sealed record WartosciStanuPoczatkowego(
    decimal PrzychodNarastajaco,
    decimal KosztyNarastajaco,
    decimal RemanentPoczatkowy,
    decimal ZaliczkiPitZaplacone,
    decimal NadwyzkaVatDoPrzeniesienia,
    decimal SkladkiSpoleczneZaplacone,
    decimal SkladkiZdrowotneZaplacone,
    IReadOnlyList<StrataZLatUbieglych> Straty,
    string? Uwagi);

public sealed class StanPoczatkowy : AggregateRoot<StanPoczatkowyId>, ITenantOwned
{
    public const int MaksymalnaLiczbaStrat = 20;

    private StanPoczatkowy()
        : base(new StanPoczatkowyId(Guid.AllBitsSet))
    {
    }

    private StanPoczatkowy(StanPoczatkowyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public int Rok { get; private set; }

    public StatusStanuPoczatkowego Status { get; private set; }

    public WartosciStanuPoczatkowego Wartosci { get; private set; } = new(0, 0, 0, 0, 0, 0, 0, [], null);

    public int LiczbaKorekt { get; private set; }

    public string? OstatniaKorektaPowod { get; private set; }

    public static Result<StanPoczatkowy> Utworz(StanPoczatkowyId id, TenantId tenantId, int rok, WartosciStanuPoczatkowego wartosci)
    {
        var walidacja = Waliduj(rok, wartosci);
        return walidacja.IsFailure
            ? walidacja.Error
            : new StanPoczatkowy(id) { TenantId = tenantId, Rok = rok, Status = StatusStanuPoczatkowego.Roboczy, Wartosci = wartosci };
    }

    public Result Zapisz(WartosciStanuPoczatkowego wartosci)
    {
        if (Status == StatusStanuPoczatkowego.Zatwierdzony)
        {
            return Error.BusinessRule("firma.stan_zatwierdzony", "Zatwierdzony stan początkowy można zmienić wyłącznie korektą.");
        }

        var walidacja = Waliduj(Rok, wartosci);
        if (walidacja.IsFailure)
        {
            return walidacja;
        }

        Wartosci = wartosci;
        return Result.Success();
    }

    public Result Zatwierdz()
    {
        if (Status == StatusStanuPoczatkowego.Zatwierdzony)
        {
            return Error.BusinessRule("firma.stan_zatwierdzony", "Stan początkowy jest już zatwierdzony.").WithKey("firma.stan_zatwierdzony.juz");
        }

        Status = StatusStanuPoczatkowego.Zatwierdzony;
        Raise(new StanPoczatkowyZatwierdzony(TenantId.Value, Rok));
        return Result.Success();
    }

    public Result Koryguj(WartosciStanuPoczatkowego wartosci, string? powod)
    {
        if (Status != StatusStanuPoczatkowego.Zatwierdzony)
        {
            return Error.BusinessRule("firma.stan_roboczy", "Korekta dotyczy tylko zatwierdzonego stanu początkowego.");
        }

        if (string.IsNullOrWhiteSpace(powod) || powod.Trim().Length > 500)
        {
            return Error.Validation("firma.korekta_powod", "Powód korekty jest wymagany (do 500 znaków).");
        }

        var walidacja = Waliduj(Rok, wartosci);
        if (walidacja.IsFailure)
        {
            return walidacja;
        }

        Wartosci = wartosci;
        LiczbaKorekt++;
        OstatniaKorektaPowod = powod.Trim();
        return Result.Success();
    }

    private static Result Waliduj(int rok, WartosciStanuPoczatkowego w)
    {
        var bledy = new Dictionary<string, string[]>();
        if (rok is < 2000 or > 2100)
        {
            bledy["rok"] = ["Rok poza dozwolonym zakresem."];
        }

        var nieujemne = new[]
        {
            (nameof(w.PrzychodNarastajaco), w.PrzychodNarastajaco), (nameof(w.KosztyNarastajaco), w.KosztyNarastajaco),
            (nameof(w.RemanentPoczatkowy), w.RemanentPoczatkowy), (nameof(w.ZaliczkiPitZaplacone), w.ZaliczkiPitZaplacone),
            (nameof(w.NadwyzkaVatDoPrzeniesienia), w.NadwyzkaVatDoPrzeniesienia), (nameof(w.SkladkiSpoleczneZaplacone), w.SkladkiSpoleczneZaplacone),
            (nameof(w.SkladkiZdrowotneZaplacone), w.SkladkiZdrowotneZaplacone),
        };
        foreach (var (nazwa, wartosc) in nieujemne.Where(p => p.Item2 < 0m))
        {
            bledy[nazwa] = ["Kwota nie może być ujemna."];
        }

        if (w.Straty.Count > MaksymalnaLiczbaStrat
            || w.Straty.Any(s => s.Kwota < 0m || s.Odliczono < 0m || s.Odliczono > s.Kwota || s.Rok is < 2000 or > 2100))
        {
            bledy[nameof(w.Straty)] = ["Straty: rok 2000–2100, kwoty nieujemne, odliczono ≤ kwota, najwyżej " + MaksymalnaLiczbaStrat + " pozycji."];
        }

        if (w.Uwagi is { Length: > 2000 })
        {
            bledy[nameof(w.Uwagi)] = ["Uwagi mogą mieć najwyżej 2000 znaków."];
        }

        return bledy.Count > 0 ? Error.Validation("firma.stan_niepoprawny", "Stan początkowy jest niepoprawny.", bledy) : Result.Success();
    }
}
