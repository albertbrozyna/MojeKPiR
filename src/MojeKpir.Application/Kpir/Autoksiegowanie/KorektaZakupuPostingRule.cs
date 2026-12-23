using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>
/// Korekta zakupu (ADR-080): różnica kosztu ze znakiem w kolumnach wg kategorii pozycji. Przyczyna następcza — w dniu otrzymania korekty, błąd rachunkowy
/// lub oczywista omyłka — w dniu dokumentu pierwotnego (art. 22 ust. 7c ustawy o PIT); zamknięty okres → odrzucenie do decyzji użytkownika.
/// </summary>
public sealed class KorektaZakupuPostingRule(ITranslator translator) : DokumentZakupuPostingRule(translator)
{
    public const string KodRegulyKorektyZakupu = "dokument.korekta_zakupu";

    public override string Kod => KodRegulyKorektyZakupu;

    public override RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirKorektyZakupuRuleKeys.RegulyKsiegowaniaKorektZakupu;

    public override bool Obsluguje(DokumentDoKsiegowania dokument) =>
        dokument is { CzyKsiegowany: true, Kierunek: KierunekDokumentu.Zakup, Koszty.Count: > 0, Korekta: not null, DataUjecia: not null };

    public override DateOnly DataZdarzenia(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane) => dokument.DataUjecia!.Value;
}

public static class KpirKorektyZakupuRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> RegulyKsiegowaniaKorektZakupu = new("kpir.reguly_ksiegowania_korekt_zakupu");
}

internal sealed class KpirKorektyZakupuRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(KpirKorektyZakupuRuleKeys.RegulyKsiegowaniaKorektZakupu.Name, typeof(IReadOnlyList<RegulaKsiegowaniaKpir>), "Reguły auto-księgowania korekt zakupu do KPiR", "reguły")];
}
