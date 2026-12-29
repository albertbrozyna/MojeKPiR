using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale.Jpk;

/// <summary>
/// Reguła JPK_ST: identyfikacja schematu i kody słowników MF (metoda amortyzacji, sposób nabycia, przyczyna wykreślenia).
/// <paramref name="Metody"/> — kod metody z reguły <c>st.metody_amortyzacji</c> na kod schematu.
/// </summary>
public sealed record RegulaJpkSt(
    string KodFormularza,
    string KodSystemowy,
    string WersjaSchemy,
    int Wariant,
    string Znacznik,
    IReadOnlyDictionary<string, string> Metody,
    string InnaMetoda,
    IReadOnlyDictionary<SposobNabyciaSrodka, string> SposobyNabycia,
    string InnySposobNabycia,
    IReadOnlyDictionary<PrzyczynaWykresleniaSrodka, string> PrzyczynyWykreslenia,
    string InnaPrzyczyna);

/// <summary>Forma opodatkowania, przy której zamiast ewidencji prowadzi się wykaz środków trwałych (węzeł EWP), i jej znacznik w schemacie.</summary>
public sealed record RegulaWykazuSt(string Forma, string Znacznik);

/// <summary>Wartości wyłącznie w danych <c>Reguly/Dane/st/jpk.json</c> i <c>jpk-wykaz.json</c>.</summary>
public static class JpkStRuleKeys
{
    public static readonly RuleKey<RegulaJpkSt> Jpk = new("st.jpk");
    public static readonly RuleKey<RegulaWykazuSt> Wykaz = new("st.jpk_wykaz");
}

internal sealed class JpkStRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(JpkStRuleKeys.Jpk.Name, typeof(RegulaJpkSt), "Generowanie JPK_ST: schemat i kody metod amortyzacji, sposobów nabycia i przyczyn wykreślenia", "wzór"),
        new(JpkStRuleKeys.Wykaz.Name, typeof(RegulaWykazuSt), "Generowanie JPK_ST: wykaz środków trwałych przy ryczałcie", "wzór"),
    ];
}
