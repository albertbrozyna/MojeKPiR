using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Infrastructure.Persistence;

/// <summary>
/// Jedno połączenie z bazą na całe zapytanie. Bez tego EF pobiera połączenie z puli osobno dla każdego SQL-a, a każde pobranie to jeszcze reset sesji i ustawienie
/// zmiennych RLS — przy kalendarzu lub raporcie kilkadziesiąt zbędnych rund do bazy (ADR-106). Komendy mają to samo dzięki transakcji.
/// Działa po ustaleniu firmy [400], a zmiana firmy w trakcie ustawia zmienne na otwartym połączeniu (<see cref="ITenantContext.SwitchAsync"/>).
/// </summary>
[PipelineOrder(590)]
public sealed class PolaczenieZapytaniaBehavior<TRequest, TResponse>(AppDbContext db) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private static readonly bool Dotyczy = typeof(ITenantScoped).IsAssignableFrom(typeof(TRequest)) && !typeof(IBaseCommand).IsAssignableFrom(typeof(TRequest))
        && !Attribute.IsDefined(typeof(TRequest), typeof(BezWspolnegoPolaczeniaAttribute), inherit: false);

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!Dotyczy)
        {
            return await next().ConfigureAwait(false);
        }

        // EF liczy otwarcia, więc zapytanie zagnieżdżone w komendzie albo innym zapytaniu nie zamknie połączenia przed czasem.
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await next().ConfigureAwait(false);
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
