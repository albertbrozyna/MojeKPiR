using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Agent;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Agent;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Agent;

public static class AgentInfrastructureExtensions
{
    public static IServiceCollection AddAgentInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ISesjaAgentaRepository, SesjaAgentaRepository>();
        services.AddSingleton<IReencryptable, SesjeAgentaReencryptor>();
        return services;
    }
}

internal sealed class SesjaAgentaConfiguration : IEntityTypeConfiguration<SesjaAgenta>
{
    public void Configure(EntityTypeBuilder<SesjaAgenta> builder)
    {
        builder.ToTable("agent_sesje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Tytul).HasMaxLength(ReguliSesjiAgenta.MaksTytul);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Transkrypt).IsRequired();
        builder.Property(x => x.PlanHash).HasMaxLength(64);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.UserId, x.ZmienionoO }).HasDatabaseName("ix_agent_sesje_uzytkownik");
    }
}

internal sealed class SesjaAgentaRepository(AppDbContext db) : ISesjaAgentaRepository
{
    public void Add(SesjaAgenta sesja) => db.Set<SesjaAgenta>().Add(sesja);

    public void Remove(SesjaAgenta sesja) => db.Set<SesjaAgenta>().Remove(sesja);

    public async Task<SesjaAgenta?> GetAsync(SesjaAgentaId id, Guid userId, CancellationToken cancellationToken) =>
        await db.Set<SesjaAgenta>().FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SesjaAgenta>> ListAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        await db.Set<SesjaAgenta>().Where(s => s.UserId == userId).OrderByDescending(s => s.ZmienionoO).ThenByDescending(s => s.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Set<SesjaAgenta>().CountAsync(s => s.UserId == userId, cancellationToken).ConfigureAwait(false);

    public async Task<int> RemoveExpiredAsync(DateTimeOffset przed, CancellationToken cancellationToken) =>
        await db.Set<SesjaAgenta>()
            .Where(s => s.ZmienionoO < przed
                && s.Status != StatusSesjiAgenta.OczekujePotwierdzenia && s.Status != StatusSesjiAgenta.Wykonywanie && s.Status != StatusSesjiAgenta.Cofanie)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Re-szyfrowanie transkryptów i planów sesji po rotacji DEK tenanta.</summary>
internal sealed class SesjeAgentaReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "agent-sesje";

    public IReadOnlyCollection<string> Kolumny => ["agent_sesje.transkrypt", "agent_sesje.plan"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var s in await db.Set<SesjaAgenta>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize)
            {
                break;
            }

            var id = s.Id.Value.ToString();
            var transkrypt = new EncryptionContext(tenant, AgentPurposes.Transkrypt, id);
            var plan = new EncryptionContext(tenant, AgentPurposes.Plan, id);
            var zmieniono = false;
            if (await encryptor.NeedsReencryptionAsync(s.Transkrypt, tenant, cancellationToken).ConfigureAwait(false))
            {
                s.ZapiszTranskrypt(await encryptor.EncryptAsync(await encryptor.DecryptAsync(s.Transkrypt, transkrypt, cancellationToken).ConfigureAwait(false), transkrypt, cancellationToken).ConfigureAwait(false), s.ZmienionoO);
                zmieniono = true;
            }

            if (s.Plan is not null && await encryptor.NeedsReencryptionAsync(s.Plan, tenant, cancellationToken).ConfigureAwait(false))
            {
                s.PodmienPlanZaszyfrowany(await encryptor.EncryptAsync(await encryptor.DecryptAsync(s.Plan, plan, cancellationToken).ConfigureAwait(false), plan, cancellationToken).ConfigureAwait(false));
                zmieniono = true;
            }

            if (zmieniono)
            {
                done++;
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
