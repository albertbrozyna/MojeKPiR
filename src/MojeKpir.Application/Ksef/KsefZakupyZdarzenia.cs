using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Ksef;

/// <summary>Jedno powiadomienie na przebieg dla osób, które mogą importować faktury. Typ można wyciszyć w preferencjach.</summary>
internal sealed class NoweFakturyZakupuKsefHandler(
    ITenantContext tenant, ICzlonkostwoRepository czlonkowie, IRolaRepository role, INotificationService powiadomienia, ITranslator translator) : IEventHandler<NoweFakturyZakupuKsef>
{
    public const string Typ = "ksef.zakupy";

    public async Task Handle(NoweFakturyZakupuKsef domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        var uprawnione = (await role.ListAsync(cancellationToken).ConfigureAwait(false)).Where(r => r.Uprawnienia.Contains("ksef.import")).Select(r => r.Id.Value).ToHashSet();
        var tresc = translator.T("ksef.powiadomienie.zakupy_tresc", new Dictionary<string, object?> { ["liczba"] = domainEvent.Liczba });
        foreach (var c in (await czlonkowie.ListAsync(cancellationToken).ConfigureAwait(false)).Where(c => c.JestAktywne && c.Role.Any(uprawnione.Contains)))
        {
            await powiadomienia.NotifyAsync(
                new NotificationRequest(
                    c.UserId.Value, Typ, translator.T("ksef.powiadomienie.zakupy_tytul"), tresc, $"ksef-zakupy:{domainEvent.ImportId:N}:{domainEvent.Przebieg}", PoziomPowiadomienia.Info,
                    "/ksef/zakupy"),
                cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>Usunięty albo anulowany dokument zakupu zwalnia fakturę z KSeF — można ją zaimportować jeszcze raz.</summary>
internal sealed class ZwolnienieFakturyKsefHandler(ITenantContext tenant, IKsefZakupyRepository zakupy) : IEventHandler<DokumentZakupuUsuniety>, IEventHandler<DokumentZakupuAnulowany>
{
    public Task Handle(DokumentZakupuUsuniety domainEvent, CancellationToken cancellationToken) => ZwolnijAsync(domainEvent.TenantId, domainEvent.DokumentId, cancellationToken);

    public Task Handle(DokumentZakupuAnulowany domainEvent, CancellationToken cancellationToken) => ZwolnijAsync(domainEvent.TenantId, domainEvent.DokumentId, cancellationToken);

    private async Task ZwolnijAsync(Guid tenantId, Guid dokumentId, CancellationToken ct)
    {
        await tenant.SwitchAsync(new TenantId(tenantId), ct).ConfigureAwait(false);
        foreach (var f in await zakupy.PoDokumencieAsync(dokumentId, ct).ConfigureAwait(false))
        {
            f.ZwolnijDokument(dokumentId);
        }
    }
}
