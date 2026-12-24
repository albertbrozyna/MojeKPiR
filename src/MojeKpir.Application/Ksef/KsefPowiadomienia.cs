using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Ksef;

/// <summary>Powiadamia osobę, która zleciła wysyłkę, gdy faktura nie dotarła do KSeF i potrzebna jest jej decyzja.</summary>
internal sealed class PowiadomienieKsefHandler(ITenantContext tenant, IKsefRepository ksef, INotificationService powiadomienia)
    : IEventHandler<FakturaOdrzuconaPrzezKsef>, IEventHandler<WysylkaKsefWstrzymana>
{
    public const string Typ = "ksef.wysylka";

    public Task Handle(FakturaOdrzuconaPrzezKsef domainEvent, CancellationToken cancellationToken) =>
        PowiadomAsync(domainEvent.TenantId, domainEvent.WysylkaId, "odrzucona", "KSeF odrzucił fakturę", cancellationToken);

    public Task Handle(WysylkaKsefWstrzymana domainEvent, CancellationToken cancellationToken) =>
        PowiadomAsync(domainEvent.TenantId, domainEvent.WysylkaId, "wstrzymana", "Wysyłka do KSeF wstrzymana", cancellationToken);

    private async Task PowiadomAsync(Guid tenantId, Guid wysylkaId, string rodzaj, string tytul, CancellationToken ct)
    {
        await tenant.SwitchAsync(new TenantId(tenantId), ct).ConfigureAwait(false);
        if (await ksef.WysylkaAsync(new WysylkaKsefId(wysylkaId), ct).ConfigureAwait(false) is not { ZleconoPrzez: { } adresat } w)
        {
            return;
        }

        await powiadomienia.NotifyAsync(
            new NotificationRequest(
                adresat, Typ, $"{tytul}: {w.NumerFaktury}", w.OpisBledu ?? "Sprawdź szczegóły wysyłki.", $"ksef:{w.Id.Value:N}:{rodzaj}:{w.ZakonczonoO?.ToUnixTimeSeconds() ?? w.Proby}",
                PoziomPowiadomienia.Pilne, "/ksef"),
            ct).ConfigureAwait(false);
    }
}
