using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.SrodkiTrwale.Jpk;

/// <summary>Zwolnienie z przesyłania JPK_ST za lata obowiązywania reguły: podstawa dla ryczałtu (<paramref name="Wykaz"/>) i dla prowadzących księgę (<paramref name="Ewidencja"/>).</summary>
public sealed record ZwolnienieJpkSt(string Wykaz, string Ewidencja);

public static class ZwolnienieJpkStRuleKeys
{
    public static readonly RuleKey<ZwolnienieJpkSt> Zwolnienie = new("st.jpk_zwolnienie");
}

internal sealed class ZwolnienieJpkStRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(ZwolnienieJpkStRuleKeys.Zwolnienie.Name, typeof(ZwolnienieJpkSt), "JPK_ST: lata, za które pliku nie trzeba składać", "podstawa")];
}
