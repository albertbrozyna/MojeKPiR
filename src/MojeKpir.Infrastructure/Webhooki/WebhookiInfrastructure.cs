using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Webhooki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Webhooki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Webhooki;

public static class WebhookiInfrastructureExtensions
{
    public static IServiceCollection AddWebhookiInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<WebhookiOptions>(configuration.GetSection(WebhookiOptions.Section));
        services.AddScoped<ISubskrypcjaWebhookaRepository, SubskrypcjaWebhookaRepository>();
        services.AddScoped<IDostawaWebhookaRepository, DostawaWebhookaRepository>();
        services.AddSingleton<IReencryptable, SekretyWebhookowReencryptor>();
        services.AddSingleton<IWebhookEventCatalog, WebhookEventCatalog>();
        services.AddSingleton<IWebhookEnvelopeFactory, WebhookEnvelopeFactory>();
        services.AddScoped<IWebhookSender, WebhookSender>();

        // Dostarczanie przez outbox: fan-out dla każdego kontraktu zdarzeń (open generic) i handler pojedynczej dostawy.
        services.AddScoped(typeof(IEventHandler<>), typeof(WebhookFanOutHandler<>));
        services.AddScoped<IEventHandler<DostawaWebhookaZaplanowana>, DostawaWebhookaHandler>();
        return services;
    }
}

internal sealed class SubskrypcjaWebhookaConfiguration : IEntityTypeConfiguration<SubskrypcjaWebhooka>
{
    private static readonly ValueComparer<IReadOnlyList<string>> Comparer = new(
        (a, b) => a != null && b != null && a.SequenceEqual(b), v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode(StringComparison.Ordinal))), v => v.ToList());

    public void Configure(EntityTypeBuilder<SubskrypcjaWebhooka> builder)
    {
        builder.ToTable("webhooki_subskrypcje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(ReguliWebhookow.MaksNazwa);
        builder.Property(x => x.Url).HasMaxLength(ReguliWebhookow.MaksUrl);
        builder.Property(x => x.TypyZdarzen).HasConversion(
            v => string.Join(' ', v), v => v.Split(' ', StringSplitOptions.RemoveEmptyEntries), Comparer).HasMaxLength(ReguliWebhookow.MaksTypow * (ReguliWebhookow.MaksKodTypu + 1));
        builder.Property(x => x.SekretZaszyfrowany).HasMaxLength(512);
        builder.Ignore(x => x.DomainEvents);
    }
}

internal sealed class DostawaWebhookaConfiguration : IEntityTypeConfiguration<DostawaWebhooka>
{
    public void Configure(EntityTypeBuilder<DostawaWebhooka> builder)
    {
        builder.ToTable("webhooki_dostawy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.TypZdarzenia).HasMaxLength(ReguliWebhookow.MaksKodTypu);
        builder.Property(x => x.Ladunek).HasMaxLength(ReguliWebhookow.MaksLadunek);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Odpowiedz).HasMaxLength(ReguliWebhookow.MaksOdpowiedz);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.SubskrypcjaId, x.UtworzonoO }).HasDatabaseName("ix_webhooki_dostawy_subskrypcja");
        builder.HasIndex(x => new { x.TenantId, x.Status }).HasDatabaseName("ix_webhooki_dostawy_status");
    }
}

internal sealed class SubskrypcjaWebhookaRepository(AppDbContext db) : ISubskrypcjaWebhookaRepository
{
    public void Add(SubskrypcjaWebhooka subskrypcja) => db.Set<SubskrypcjaWebhooka>().Add(subskrypcja);

    public void Remove(SubskrypcjaWebhooka subskrypcja) => db.Set<SubskrypcjaWebhooka>().Remove(subskrypcja);

    public async Task<SubskrypcjaWebhooka?> GetAsync(SubskrypcjaWebhookaId id, CancellationToken cancellationToken) =>
        await db.Set<SubskrypcjaWebhooka>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SubskrypcjaWebhooka>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<SubskrypcjaWebhooka>().OrderBy(s => s.Nazwa).ThenBy(s => s.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class DostawaWebhookaRepository(AppDbContext db) : IDostawaWebhookaRepository
{
    public void Add(DostawaWebhooka dostawa) => db.Set<DostawaWebhooka>().Add(dostawa);

    public async Task<DostawaWebhooka?> GetAsync(DostawaWebhookaId id, CancellationToken cancellationToken) =>
        await db.Set<DostawaWebhooka>().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DostawaWebhooka>> ListAsync(
        SubskrypcjaWebhookaId subskrypcja, StatusDostawyWebhooka? status, DateTimeOffset? przed, int limit, CancellationToken cancellationToken) =>
        await db.Set<DostawaWebhooka>()
            .Where(d => d.SubskrypcjaId == subskrypcja && (status == null || d.Status == status) && (przed == null || d.UtworzonoO < przed))
            .OrderByDescending(d => d.UtworzonoO).ThenByDescending(d => d.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountOpenAsync(CancellationToken cancellationToken) =>
        await db.Set<DostawaWebhooka>().CountAsync(d => !d.Test && (d.Status == StatusDostawyWebhooka.Oczekuje || d.Status == StatusDostawyWebhooka.Ponawianie), cancellationToken).ConfigureAwait(false);

    public async Task<int> CountTestsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        await db.Set<DostawaWebhooka>().CountAsync(d => d.Test && d.UtworzonoO >= since, cancellationToken).ConfigureAwait(false);

    public async Task RemoveForSubscriptionAsync(SubskrypcjaWebhookaId subskrypcja, CancellationToken cancellationToken) =>
        await db.Set<DostawaWebhooka>().Where(d => d.SubskrypcjaId == subskrypcja).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Re-szyfrowanie sekretów subskrypcji po rotacji DEK tenanta.</summary>
internal sealed class SekretyWebhookowReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "webhook-sekret";

    public IReadOnlyCollection<string> Kolumny => ["webhooki_subskrypcje.sekret_zaszyfrowany"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var s in await db.Set<SubskrypcjaWebhooka>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(s.SekretZaszyfrowany, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, WebhookiPurpose.Sekret, s.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(s.SekretZaszyfrowany, context, cancellationToken).ConfigureAwait(false);
            s.PodmienSekret(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}

internal static class WebhookiPurpose
{
    public const string Sekret = "webhook-sekret";
}
