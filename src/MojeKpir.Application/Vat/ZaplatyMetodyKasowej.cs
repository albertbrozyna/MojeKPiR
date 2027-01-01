using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

public static class MetodaKasowaVatRuleKeys
{
    public static readonly RuleKey<ZasadyMetodyKasowejVat> Zasady = new("vat.metoda_kasowa");
}

internal sealed class MetodaKasowaVatRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions => [new(MetodaKasowaVatRuleKeys.Zasady.Name, typeof(ZasadyMetodyKasowejVat), "VAT — metoda kasowa: obowiązek bez zapłaty", "dni")];
}

/// <summary>
/// Pełna zapłata dokumentu ustala okres zapisów czekających na zapłatę (art. 21 ust. 1, art. 86 ust. 10e). Zapłaty z różnych miesięcy zostawiają zapis do decyzji użytkownika,
/// bo podatek powstaje wtedy częściami; tak samo sprzedaż zapłacona po 180 dniach, gdzie okres zależy od statusu nabywcy.
/// </summary>
internal sealed class ZaplataDokumentuVatHandler(ITenantContext tenant, IRozrachunkiRepository rozrachunki, IVatRepository vat, EwidencjonowanieVat ewidencja)
    : IEventHandler<RozrachunekRozliczony>
{
    public async Task Handle(RozrachunekRozliczony domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (domainEvent.DokumentId is { } dokument
            && await rozrachunki.RozrachunekAsync(new RozrachunekId(domainEvent.RozrachunekId), cancellationToken).ConfigureAwait(false) is { } r)
        {
            await ewidencja.UjmijZaplaconeAsync(await vat.ZapisyDokumentuAsync(dokument, cancellationToken).ConfigureAwait(false), r, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class CofnietaZaplataDokumentuVatHandler(ITenantContext tenant, IVatRepository vat) : IEventHandler<RozrachunekOtwartyPonownie>
{
    public async Task Handle(RozrachunekOtwartyPonownie domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (domainEvent.DokumentId is not { } dokument)
        {
            return;
        }

        // Okres już rozliczony zostaje — zmienia go dopiero korekta rozliczenia.
        foreach (var z in (await vat.ZapisyDokumentuAsync(dokument, cancellationToken).ConfigureAwait(false))
            .Where(z => z.RozliczenieId is null && z.Uzasadnienie == EwidencjonowanieVat.ZZaplaty))
        {
            z.CzekajNa(PowodyOczekiwaniaVat.Zaplata);
        }
    }
}
