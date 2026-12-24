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

/// <summary>Wartości wyłącznie w danych <c>Reguly/Dane/st/jpk.json</c>.</summary>
public static class JpkStRuleKeys
{
    public static readonly RuleKey<RegulaJpkSt> Jpk = new("st.jpk");
}

internal sealed class JpkStRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(JpkStRuleKeys.Jpk.Name, typeof(RegulaJpkSt), "Generowanie JPK_ST: schemat i kody metod amortyzacji, sposobów nabycia i przyczyn wykreślenia", "wzór")];
}
