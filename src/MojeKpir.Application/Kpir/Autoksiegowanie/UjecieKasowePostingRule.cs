using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>Przychód ujęty w dniu zapłaty (art. 14c ust. 2 ustawy o PIT): numer faktury i dzień powstania przychodu wg objaśnień 3 i 4 do wzoru księgi.</summary>
public sealed class PrzychodKasowyPostingRule(ITranslator translator) : FakturaSprzedazyPostingRule(translator)
{
    public const string Agregat = "UjecieKasowe";
    public const string KodPrzychodu = "kasowy.przychod";

    public override string Kod => KodPrzychodu;

    public override RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirKasoweRuleKeys.RegulyKsiegowania;

    public override bool Obsluguje(DokumentDoKsiegowania dokument) => dokument is { CzyKsiegowany: true, Agregat: Agregat, Kierunek: KierunekDokumentu.Sprzedaz };
}

/// <summary>Koszt potrącony w dniu zapłaty (art. 22 ust. 4a ustawy o PIT), w kolumnach wg kategorii pozycji dokumentu.</summary>
public sealed class KosztKasowyPostingRule(ITranslator translator) : DokumentZakupuPostingRule(translator)
{
    public const string KodKosztu = "kasowy.koszt";

    public override string Kod => KodKosztu;

    public override RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirKasoweRuleKeys.RegulyKsiegowania;

    public override bool Obsluguje(DokumentDoKsiegowania dokument) => dokument is { CzyKsiegowany: true, Agregat: PrzychodKasowyPostingRule.Agregat, Kierunek: KierunekDokumentu.Zakup };
}

public static class KpirKasoweRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> RegulyKsiegowania = new("kpir.reguly_ksiegowania_kasowego");
}

internal sealed class KpirKasoweRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(KpirKasoweRuleKeys.RegulyKsiegowania.Name, typeof(IReadOnlyList<RegulaKsiegowaniaKpir>), "Reguły księgowania przychodów i kosztów w dniu zapłaty (metoda kasowa)", "reguły")];
}

/// <summary>Ujęcia kasowe jako źródło księgowania: dane dokumentu z kwotą i dniem zapłaty.</summary>
internal sealed class UjeciaKasoweDoKsiegowania(IUjeciaKasoweRepository ujecia, FakturyDoKsiegowania faktury, ZakupyDoKsiegowania zakupy) : IZrodloDokumentowKsiegowania
{
    public async Task<DokumentDoKsiegowania?> ZnajdzAsync(Guid id, CancellationToken cancellationToken) =>
        await ujecia.GetAsync(new UjecieKasoweId(id), cancellationToken).ConfigureAwait(false) is { Cofniete: false } u ? await DokumentAsync(u, cancellationToken).ConfigureAwait(false) : null;

    public async Task<DokumentDoKsiegowania?> DokumentAsync(UjecieKasowe u, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(u);
        var dokument = await faktury.ZnajdzAsync(u.DokumentId, cancellationToken).ConfigureAwait(false) ?? await zakupy.ZnajdzAsync(u.DokumentId, cancellationToken).ConfigureAwait(false);
        var kwota = u.Przychod + u.Koszty.Sum(k => k.Kwota);
        return dokument is null ? null : dokument with
        {
            Id = u.Id.Value, Typ = PrzychodKasowyPostingRule.Agregat, Agregat = PrzychodKasowyPostingRule.Agregat, CzyKsiegowany = true, DataWystawienia = u.Data, DataSprzedazy = null,
            Netto = kwota, Vat = 0m, Brutto = kwota, Koszty = u.Koszty.ToDictionary(k => k.Pole, k => k.Kwota, StringComparer.Ordinal), Korekta = null, DataUjecia = null, CzescDokumentuId = u.DokumentId,
        };
    }
}
