using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Akcje;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Akcje;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Akcje;

public static class AkcjeInfrastructureExtensions
{
    public static IServiceCollection AddAkcjeInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IDostosowanieAkcjiRepository, DostosowanieAkcjiRepository>();
        services.AddScoped<IAkcjaWlasnaRepository, AkcjaWlasnaRepository>();
        services.AddSingleton<IReencryptable, SekretyAkcjiWlasnychReencryptor>();
        services.AddSingleton<IWebhookTransport, SafeWebhookTransport>();
        services.AddScoped<ICustomActionHandler, WebhookActionHandler>();
        return services;
    }
}

internal sealed class DostosowanieAkcjiConfiguration : IEntityTypeConfiguration<DostosowanieAkcji>
{
    public void Configure(EntityTypeBuilder<DostosowanieAkcji> builder)
    {
        builder.ToTable("akcje_dostosowania");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.TypZasobu).HasMaxLength(ReguliAkcji.MaksKod);
        builder.Property(x => x.KodAkcji).HasMaxLength(ReguliAkcji.MaksKod);
        builder.Property(x => x.Etykieta).HasMaxLength(ReguliAkcji.MaksEtykieta);
        builder.Property(x => x.Grupa).HasMaxLength(ReguliAkcji.MaksGrupa);
        builder.Property(x => x.Ikona).HasMaxLength(48);
        builder.Property(x => x.Potwierdzenie).HasMaxLength(ReguliAkcji.MaksPotwierdzenie);
        builder.Property(x => x.Skrot).HasMaxLength(24);
        builder.Property(x => x.Styl).HasMaxLength(16);
        builder.Ignore(x => x.DomainEvents);

        // Jedno dostosowanie na (tenant, typ, kod) dla firmy i jedno na (tenant, użytkownik, typ, kod) dla użytkownika.
        builder.HasIndex(x => new { x.TenantId, x.TypZasobu, x.KodAkcji }).IsUnique().HasFilter("uzytkownik_id IS NULL")
            .HasDatabaseName("ux_akcje_dostosowania_firma");
        builder.HasIndex(x => new { x.TenantId, x.UzytkownikId, x.TypZasobu, x.KodAkcji }).IsUnique().HasFilter("uzytkownik_id IS NOT NULL")
            .HasDatabaseName("ux_akcje_dostosowania_uzytkownik");
    }
}

internal sealed class AkcjaWlasnaConfiguration : IEntityTypeConfiguration<AkcjaWlasna>
{
    public void Configure(EntityTypeBuilder<AkcjaWlasna> builder)
    {
        builder.ToTable("akcje_wlasne");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.TypZasobu).HasMaxLength(ReguliAkcji.MaksKod);
        builder.Property(x => x.Kod).HasMaxLength(ReguliAkcji.MaksKod);
        builder.Property(x => x.Etykieta).HasMaxLength(ReguliAkcji.MaksEtykieta);
        builder.Property(x => x.TypHandlera).HasMaxLength(ReguliAkcji.MaksKod);
        builder.Property(x => x.Konfiguracja).HasMaxLength(2000);
        builder.Property(x => x.SekretZaszyfrowany).HasMaxLength(512);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Kod }).IsUnique();
    }
}

internal sealed class DostosowanieAkcjiRepository(AppDbContext db) : IDostosowanieAkcjiRepository
{
    public void Add(DostosowanieAkcji dostosowanie) => db.Set<DostosowanieAkcji>().Add(dostosowanie);

    public void Remove(DostosowanieAkcji dostosowanie) => db.Set<DostosowanieAkcji>().Remove(dostosowanie);

    public async Task<DostosowanieAkcji?> GetAsync(DostosowanieAkcjiId id, CancellationToken cancellationToken) =>
        await db.Set<DostosowanieAkcji>().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DostosowanieAkcji>> ListAsync(Guid? uzytkownikId, string? typZasobu, CancellationToken cancellationToken) =>
        await db.Set<DostosowanieAkcji>()
            .Where(d => d.UzytkownikId == null || (uzytkownikId != null && d.UzytkownikId == uzytkownikId))
            .Where(d => typZasobu == null || d.TypZasobu == typZasobu)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DostosowanieAkcji?> FindAsync(Guid? uzytkownikId, string typZasobu, string kodAkcji, CancellationToken cancellationToken) =>
        await db.Set<DostosowanieAkcji>()
            .FirstOrDefaultAsync(d => d.UzytkownikId == uzytkownikId && d.TypZasobu == typZasobu && d.KodAkcji == kodAkcji, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DostosowanieAkcji>> ListForActionAsync(string typZasobu, string kodAkcji, CancellationToken cancellationToken) =>
        await db.Set<DostosowanieAkcji>().Where(d => d.TypZasobu == typZasobu && d.KodAkcji == kodAkcji).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class AkcjaWlasnaRepository(AppDbContext db) : IAkcjaWlasnaRepository
{
    public void Add(AkcjaWlasna akcja) => db.Set<AkcjaWlasna>().Add(akcja);

    public void Remove(AkcjaWlasna akcja) => db.Set<AkcjaWlasna>().Remove(akcja);

    public async Task<AkcjaWlasna?> GetAsync(AkcjaWlasnaId id, CancellationToken cancellationToken) =>
        await db.Set<AkcjaWlasna>().FirstOrDefaultAsync(a => a.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<AkcjaWlasna?> FindByKodAsync(string kod, CancellationToken cancellationToken) =>
        await db.Set<AkcjaWlasna>().FirstOrDefaultAsync(a => a.Kod == kod, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AkcjaWlasna>> ListAsync(string? typZasobu, bool tylkoWlaczone, CancellationToken cancellationToken) =>
        await db.Set<AkcjaWlasna>()
            .Where(a => (typZasobu == null || a.TypZasobu == typZasobu) && (!tylkoWlaczone || a.Wlaczona))
            .OrderBy(a => a.Kod)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Re-szyfrowanie sekretów podpisu akcji własnych po rotacji DEK tenanta.</summary>
internal sealed class SekretyAkcjiWlasnychReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "akcja-wlasna-sekret";

    public IReadOnlyCollection<string> Kolumny => ["akcje_wlasne.sekret_zaszyfrowany"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var a in await db.Set<AkcjaWlasna>().Where(x => x.SekretZaszyfrowany != null).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(a.SekretZaszyfrowany!, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, "akcja-wlasna-sekret", a.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(a.SekretZaszyfrowany!, context, cancellationToken).ConfigureAwait(false);
            a.PodmienSekret(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
