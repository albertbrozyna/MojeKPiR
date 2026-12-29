using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Ryczalt.Jpk;

/// <summary>
/// Reguła JPK_EWP: identyfikacja schematu, kody stawek (klucz kolumny ewidencji na wartość <c>TStawkaPodatku</c>), kody krajów różne w schemacie
/// i pierwszy rok obowiązku przesyłania (podatnicy składający JPK_V7M oraz pozostali).
/// </summary>
public sealed record RegulaJpkEwp(
    string KodFormularza,
    string KodSystemowy,
    string WersjaSchemy,
    int Wariant,
    IReadOnlyDictionary<string, string> Stawki,
    IReadOnlyDictionary<string, string> KrajeIdentyfikatora,
    int PierwszyRokVatMiesieczny,
    int PierwszyRokPozostali);

/// <summary>Wartości wyłącznie w danych <c>Reguly/Dane/ryczalt/jpk.json</c>.</summary>
public static class JpkEwpRuleKeys
{
    public static readonly RuleKey<RegulaJpkEwp> Jpk = new("ryczalt.jpk");
}

internal sealed class JpkEwpRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(JpkEwpRuleKeys.Jpk.Name, typeof(RegulaJpkEwp), "Generowanie JPK_EWP: schemat, kody stawek i pierwszy rok obowiązku", "wzór")];
}
