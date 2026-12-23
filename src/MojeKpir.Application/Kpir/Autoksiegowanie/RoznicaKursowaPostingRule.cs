using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Rozrachunki;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>Różnica kursowa w księdze (art. 24c ust. 1 ustawy o PIT): dodatnia w pozostałych przychodach, ujemna w pozostałych wydatkach, w dniu zapłaty.</summary>
public abstract class RoznicaKursowaPostingRule(ITranslator translator) : FakturaSprzedazyPostingRule(translator)
{
    public const string Agregat = "RoznicaKursowa";

    protected abstract RodzajRoznicyKursowej Rodzaj { get; }

    public override RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirRozniceKursoweRuleKeys.RegulyKsiegowania;

    public static string KodDla(RodzajRoznicyKursowej rodzaj) =>
        rodzaj == RodzajRoznicyKursowej.Dodatnia ? DodatniaRoznicaKursowaPostingRule.KodDodatniej : UjemnaRoznicaKursowaPostingRule.KodUjemnej;

    public override bool Obsluguje(DokumentDoKsiegowania dokument)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        return dokument.CzyKsiegowany && dokument.Agregat == Agregat && dokument.Typ == Rodzaj.ToString();
    }

    internal static DokumentDoKsiegowania Dokument(RoznicaKursowa r) => new(
        r.Id.Value, r.Rodzaj.ToString(), Agregat, r.Rodzaj == RodzajRoznicyKursowej.Dodatnia ? KierunekDokumentu.Sprzedaz : KierunekDokumentu.Zakup, r.Kwota != 0m, r.Numer, r.Data, null,
        Faktura.WalutaKrajowa, r.Kwota, 0m, r.Kwota, Kontrahent: null, NumerKsef: null);
}

public sealed class DodatniaRoznicaKursowaPostingRule(ITranslator translator) : RoznicaKursowaPostingRule(translator)
{
    public const string KodDodatniej = "roznica_kursowa.dodatnia";

    public override string Kod => KodDodatniej;

    protected override RodzajRoznicyKursowej Rodzaj => RodzajRoznicyKursowej.Dodatnia;
}

public sealed class UjemnaRoznicaKursowaPostingRule(ITranslator translator) : RoznicaKursowaPostingRule(translator)
{
    public const string KodUjemnej = "roznica_kursowa.ujemna";

    public override string Kod => KodUjemnej;

    protected override RodzajRoznicyKursowej Rodzaj => RodzajRoznicyKursowej.Ujemna;
}

public static class KpirRozniceKursoweRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> RegulyKsiegowania = new("kpir.reguly_ksiegowania_roznic_kursowych");
}

internal sealed class KpirRozniceKursoweRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(KpirRozniceKursoweRuleKeys.RegulyKsiegowania.Name, typeof(IReadOnlyList<RegulaKsiegowaniaKpir>), "Reguły auto-księgowania różnic kursowych do KPiR", "reguły")];
}
