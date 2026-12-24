using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Stawka programu w strukturze FA: <paramref name="Kod"/> — wartość pola P_12, <paramref name="Podstawa"/> i <paramref name="Podatek"/> — pola sum (P_13_x, P_14_x).
/// Kolejność na liście reguły jest kolejnością pól w pliku.
/// </summary>
public sealed record StawkaFa(
    string Stawka, string Kod, string Podstawa, string? Podatek = null, bool PrefiksPodatnika = false, bool OdwrotneObciazenie = false, bool Zwolnienie = false);

/// <summary>Struktura faktury ustrukturyzowanej w danych reguł (<c>ksef.fa</c>, ADR-090): identyfikacja schematu, limity pliku i mapowanie stawek oraz podstaw zwolnień.</summary>
public sealed record RegulaFa(
    string Schemat, string PrzestrzenNazw, string KodFormularza, string KodSystemowy, string WersjaSchemy, int Wariant, int MaksRozmiar, int MaksRozmiarZZalacznikiem,
    IReadOnlyList<StawkaFa> Stawki, IReadOnlyDictionary<string, string> PodstawyZwolnien)
{
    public StawkaFa? Stawka(string stawka) => Stawki.FirstOrDefault(s => s.Stawka == stawka);
}

/// <summary>
/// Obowiązek wystawiania faktur w KSeF (<c>ksef.obowiazek</c>, V-26): progi, do których wolno jeszcze wystawiać faktury poza systemem. Brak progów — obowiązek bez wyjątku
/// ze względu na wartość sprzedaży.
/// </summary>
public sealed record ObowiazekKsef(decimal? ProgSprzedazyRoku, int? RokProgu, decimal? ProgSprzedazyMiesiaca);

/// <summary>Zasady jednego trybu offline: dni robocze na dosłanie i oznaczenie dowodu w JPK_VAT, dopóki faktura nie ma numeru KSeF.</summary>
public sealed record TrybOfflineRegula(string Tryb, int DniRobocze, string DowodJpk, string Podstawa);

/// <summary>Tryby offline KSeF (<c>ksef.offline</c>, ADR-099).</summary>
public sealed record RegulaOffline(IReadOnlyList<TrybOfflineRegula> Tryby)
{
    public TrybOfflineRegula Dla(TrybOfflineKsef tryb) => Tryby.Single(t => t.Tryb == tryb.ToString());

    public DniDoslania Dni() =>
        new(Dla(TrybOfflineKsef.Offline24).DniRobocze, Dla(TrybOfflineKsef.Niedostepnosc).DniRobocze, Dla(TrybOfflineKsef.Awaria).DniRobocze);
}

public static class KsefRuleKeys
{
    public static readonly RuleKey<RegulaOffline> Offline = new("ksef.offline");

    public static readonly RuleKey<RegulaFa> Fa = new("ksef.fa");

    public static readonly RuleKey<ObowiazekKsef> Obowiazek = new("ksef.obowiazek");
}

internal sealed class KsefRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KsefRuleKeys.Fa.Name, typeof(RegulaFa), "Struktura faktury KSeF (FA): schemat, limity pliku, pola stawek i podstaw zwolnień", "struktura"),
        new(KsefRuleKeys.Obowiazek.Name, typeof(ObowiazekKsef), "Obowiązek wystawiania faktur w KSeF: progi sprzedaży pozwalające wystawiać faktury poza systemem", "PLN"),
        new(KsefRuleKeys.Offline.Name, typeof(RegulaOffline), "Tryby offline KSeF: dni robocze na dosłanie faktury i oznaczenie dowodu w JPK_VAT", "dni"),
    ];
}
