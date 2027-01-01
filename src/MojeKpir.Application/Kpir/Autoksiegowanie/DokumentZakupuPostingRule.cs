using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>
/// Księgowanie dokumentu zakupu (ADR-078): jeden zapis z kwotami w kolumnach kosztowych wg kategorii pozycji, w dniu wystawienia dokumentu
/// (art. 22 ust. 6b ustawy o PIT). Dokument bez kosztu podatkowego (np. zakup środka trwałego) nie jest księgowany.
/// </summary>
public class DokumentZakupuPostingRule(ITranslator translator) : FakturaSprzedazyPostingRule(translator)
{
    public new const string KodReguly = "dokument.zakup";
    private const int MaksymalnaDlugoscOpisu = 250;
    private readonly ITranslator _translator = translator;

    public override string Kod => KodReguly;

    public override RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirZakupyRuleKeys.RegulyKsiegowaniaZakupu;

    public override bool Obsluguje(DokumentDoKsiegowania dokument) =>
        dokument is { CzyKsiegowany: true, Kierunek: KierunekDokumentu.Zakup, Koszty.Count: > 0, Korekta: null, CzescDokumentuId: null };

    protected override IReadOnlyDictionary<string, decimal> Kwoty(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane) => dokument.Koszty!;

    protected override string OpisZdarzenia(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane)
    {
        var opis = string.IsNullOrWhiteSpace(dokument.Przedmiot) ? _translator.T(dane.OpisKlucz, dokument.Numer) : dokument.Przedmiot;
        return opis.Length > MaksymalnaDlugoscOpisu ? opis[..(MaksymalnaDlugoscOpisu - 1)] + "…" : opis;
    }
}

public static class KpirZakupyRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> RegulyKsiegowaniaZakupu = new("kpir.reguly_ksiegowania_zakupu");
}

internal sealed class KpirZakupyRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(KpirZakupyRuleKeys.RegulyKsiegowaniaZakupu.Name, typeof(IReadOnlyList<RegulaKsiegowaniaKpir>), "Reguły auto-księgowania dokumentów zakupu do KPiR", "reguły")];
}

/// <summary>Zatwierdzone dokumenty zakupu jako źródło księgowania.</summary>
internal sealed class ZakupyDoKsiegowania(IDokumentZakupuRepository zakupy, RejestrTypowDokumentow typy) : IZrodloDokumentowKsiegowania
{
    public async Task<DokumentDoKsiegowania?> ZnajdzAsync(Guid id, CancellationToken cancellationToken) =>
        await zakupy.GetAsync(new DokumentZakupuId(id), cancellationToken).ConfigureAwait(false) is { Status: StatusDokumentuZakupu.Zatwierdzony } d
        && ZakupySupport.Typ(typy, d.TypDokumentu) is { } typ
            ? new DokumentDoKsiegowania(
                d.Id.Value, d.TypDokumentu, typ.Agregat, typ.Kierunek, typ.CzyKsiegowany, d.NumerObcy, d.DataWystawienia, d.DataSprzedazy, Faktura.WalutaKrajowa,
                d.KosztRazem ?? 0m, 0m, d.KosztRazem ?? 0m, d.Dostawca, d.NumerKsef, Koszty: d.Koszty, Przedmiot: string.Join("; ", d.Pozycje.Select(p => p.Opis).Distinct(StringComparer.Ordinal)),
                Korekta: d.Korekta is { Przyczyna: { } przyczyna } k ? new KorektaDokumentu(przyczyna.Charakter, k.KorygowanaData, k.KorygowanyNumer, d.KorygowanyId) : null,
                DataUjecia: d.DataKosztu, DowodWewnetrzny: d.DowodWewnetrzny)
            : null;
}

/// <summary>Konsument <see cref="DokumentZakupuZatwierdzony"/>: zatwierdzony dokument trafia do bufora KPiR.</summary>
internal sealed class DokumentZakupuAutoksiegowanieHandler(ITenantContext tenant, ZakupyDoKsiegowania zrodlo, AutoksiegowanieDokumentow serwis, KsiegowanieKasowe kasowe)
    : IEventHandler<DokumentZakupuZatwierdzony>
{
    public async Task Handle(DokumentZakupuZatwierdzony domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await zrodlo.ZnajdzAsync(domainEvent.DokumentId, cancellationToken).ConfigureAwait(false) is { } dokument)
        {
            await serwis.KsiegujAsync(dokument, cancellationToken).ConfigureAwait(false);
            (await kasowe.UzgodnijAsync(dokument.Korekta?.KorygowanyId ?? dokument.Id, cancellationToken).ConfigureAwait(false)).WymagajKursu();
        }
    }
}
