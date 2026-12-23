using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>
/// Korekta sprzedaży (ADR-075): różnica netto (ze znakiem) w tej samej kolumnie co faktura. Przyczyna następcza — w okresie wystawienia korekty
/// (art. 14 ust. 1m ustawy o PIT); błąd istniejący przy wystawieniu — w dacie przychodu faktury pierwotnej (zamknięty okres → odrzucenie do decyzji użytkownika).
/// Korekta bez zmiany kwoty netto nie jest księgowana.
/// </summary>
public sealed class KorektaSprzedazyPostingRule(ITranslator translator) : FakturaSprzedazyPostingRule(translator)
{
    public const string KodRegulyKorekty = "faktura.korekta_sprzedazy";

    public override string Kod => KodRegulyKorekty;

    public override RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirKorektyRuleKeys.RegulyKsiegowaniaKorekt;

    public override bool Obsluguje(DokumentDoKsiegowania dokument) =>
        dokument is { CzyKsiegowany: true, Kierunek: KierunekDokumentu.Sprzedaz, Korekta: not null } && dokument.Netto != 0m
        && string.Equals(dokument.Agregat, AgregatyDokumentow.KorektaFaktury, StringComparison.Ordinal);

    public override DateOnly DataZdarzenia(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane) =>
        dokument.Korekta!.Charakter == CharakterPrzyczynyKorekty.Pierwotna ? dokument.Korekta.DataPierwotna : dokument.DataWystawienia;
}

public static class KpirKorektyRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> RegulyKsiegowaniaKorekt = new("kpir.reguly_ksiegowania_korekt");
}

internal sealed class KpirKorektyRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KpirKorektyRuleKeys.RegulyKsiegowaniaKorekt.Name, typeof(IReadOnlyList<RegulaKsiegowaniaKpir>), "Reguły auto-księgowania korekt sprzedaży do KPiR", "reguły"),
    ];
}
