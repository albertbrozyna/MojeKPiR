using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Tenancy;

/// <summary>Kontekst tenanta per scope (żądanie/zadanie). Źródło dla filtra EF i zmiennych sesji PostgreSQL używanych przez RLS.</summary>
internal sealed partial class TenantContext(IServiceProvider services, ILogger<TenantContext> logger) : ITenantContext
{
    public TenantId? Current { get; private set; }

    public UserId? User { get; private set; }

    public bool FilterIgnored { get; private set; }

    public void Set(TenantId? tenant, UserId? user)
    {
        Current = tenant;
        User = user;
    }

    public async Task SwitchAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        Current = tenant;

        // Połączenie może już być otwarte (transakcja komendy) — wtedy interceptor otwarcia nie zadziała ponownie.
        var db = services.GetRequiredService<AppDbContext>();
        if (db.Database.GetDbConnection().State == System.Data.ConnectionState.Open)
        {
            var value = tenant.Value.ToString();
            await db.Database.ExecuteSqlAsync($"SELECT set_config('app.current_tenant', {value}, false)", cancellationToken).ConfigureAwait(false);
        }
    }

    public IDisposable IgnoreFilter(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        LogIgnore(reason);
        FilterIgnored = true;
        return new Restore(this);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Wyłączono filtr tenanta (powód: {Reason}).")]
    private partial void LogIgnore(string reason);

    private sealed class Restore(TenantContext context) : IDisposable
    {
        public void Dispose() => context.FilterIgnored = false;
    }
}
