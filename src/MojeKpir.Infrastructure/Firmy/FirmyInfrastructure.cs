using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Firmy;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Adresy;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Firmy;

public static class FirmyInfrastructureExtensions
{
    public static IServiceCollection AddFirmyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IFirmaRepository, FirmaRepository>();
        services.AddScoped<IRachunekFirmyRepository, RachunekFirmyRepository>();
        services.AddScoped<IUlgaFirmyRepository, UlgaFirmyRepository>();
        services.AddScoped<IStanPoczatkowyRepository, StanPoczatkowyRepository>();
        services.AddSingleton<MojeKpir.Application.Security.IReencryptable, RachunkiFirmyReencryptor>();
        return services;
    }
}

internal sealed class FirmaRepository(AppDbContext db) : IFirmaRepository
{
    public void Add(Firma firma) => db.Set<Firma>().Add(firma);

    public async Task<Firma?> GetAsync(CancellationToken cancellationToken) =>
        await db.Set<Firma>().Include("_ustawienia").FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class FirmaConfiguration : IEntityTypeConfiguration<Firma>
{
    private sealed record AdresRow(string? Ulica, string? NrBudynku, string? NrLokalu, string? KodPocztowy, string? Miejscowosc, string Kraj);

    private static readonly ValueConverter<Adres?, string> AdresConverter = new(
        a => JsonSerializer.Serialize(new AdresRow(a!.Ulica, a.NrBudynku, a.NrLokalu, a.KodPocztowy, a.Miejscowosc, a.Kraj.Value), (JsonSerializerOptions?)null),
        s => Odtworz(s));

    private static Adres Odtworz(string json)
    {
        var r = JsonSerializer.Deserialize<AdresRow>(json, (JsonSerializerOptions?)null)!;
        return Adres.Create(r.Ulica, r.NrBudynku, r.NrLokalu, r.KodPocztowy, r.Miejscowosc, KodKraju.Create(r.Kraj).Value).Value;
    }

    public void Configure(EntityTypeBuilder<Firma> builder)
    {
        builder.ToTable("firmy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nip).HasMaxLength(10);
        builder.Property(x => x.Regon).HasMaxLength(14);
        builder.Property(x => x.NazwaPelna).HasMaxLength(Firma.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.NazwaSkrocona).HasMaxLength(Firma.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.AdresSiedziby).HasConversion(AdresConverter).HasColumnType("jsonb");
        builder.Property(x => x.AdresDzialalnosci).HasConversion(AdresConverter).HasColumnType("jsonb");
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.Telefon).HasMaxLength(32);
        builder.Property(x => x.PodatnikImie).HasMaxLength(Firma.MaksymalnaDlugoscImienia);
        builder.Property(x => x.PodatnikNazwisko).HasMaxLength(Firma.MaksymalnaDlugoscNazwiska);
        builder.Property(x => x.KodUrzeduSkarbowego).HasMaxLength(4);
        builder.Ignore(x => x.DanePodatnikaKompletne);
        builder.Property<List<string>>("_kodyPkd").HasColumnName("kody_pkd").HasColumnType("text[]");
        builder.Ignore(x => x.KodyPkd);
        builder.Ignore(x => x.Kompletna);
        builder.Ignore(x => x.DomainEvents);
        builder.HasMany<UstawienieFirmy>("_ustawienia").WithOne().HasForeignKey(u => u.FirmaId).OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(x => x.Ustawienia);
        builder.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class UstawienieFirmyConfiguration : IEntityTypeConfiguration<UstawienieFirmy>
{
    public void Configure(EntityTypeBuilder<UstawienieFirmy> builder)
    {
        builder.ToTable("firma_ustawienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Wartosc).HasMaxLength(32);
        builder.HasIndex(x => new { x.TenantId, x.FirmaId, x.Rodzaj, x.ObowiazujeOd }).IsUnique();
    }
}

internal sealed class RachunekFirmyConfiguration : IEntityTypeConfiguration<RachunekFirmy>
{
    public void Configure(EntityTypeBuilder<RachunekFirmy> builder)
    {
        builder.ToTable("firma_rachunki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.IbanZaszyfrowany).HasMaxLength(512);
        builder.Property(x => x.IbanIndeks).HasMaxLength(128);
        builder.Property(x => x.IbanMaskowany).HasMaxLength(40);
        builder.Property(x => x.NazwaBanku).HasMaxLength(RachunekFirmy.MaksymalnaDlugoscNazwyBanku);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.IbanIndeks }).IsUnique();
    }
}

internal sealed class UlgaFirmyConfiguration : IEntityTypeConfiguration<UlgaFirmy>
{
    public void Configure(EntityTypeBuilder<UlgaFirmy> builder)
    {
        builder.ToTable("firma_ulgi");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasMaxLength(64);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rodzaj });
    }
}

internal sealed class StanPoczatkowyConfiguration : IEntityTypeConfiguration<StanPoczatkowy>
{
    public void Configure(EntityTypeBuilder<StanPoczatkowy> builder)
    {
        builder.ToTable("stany_poczatkowe");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.OstatniaKorektaPowod).HasMaxLength(500);
        builder.Property(x => x.Wartosci)
            .HasConversion(
                w => JsonSerializer.Serialize(w, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<WartosciStanuPoczatkowego>(s, (JsonSerializerOptions?)null)!)
            .HasColumnType("jsonb");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok }).IsUnique();
    }
}

internal sealed class RachunekFirmyRepository(AppDbContext db) : IRachunekFirmyRepository
{
    public void Add(RachunekFirmy rachunek) => db.Set<RachunekFirmy>().Add(rachunek);

    public void Remove(RachunekFirmy rachunek) => db.Set<RachunekFirmy>().Remove(rachunek);

    public async Task<RachunekFirmy?> GetAsync(RachunekFirmyId id, CancellationToken cancellationToken) =>
        await db.Set<RachunekFirmy>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RachunekFirmy>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<RachunekFirmy>().ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class UlgaFirmyRepository(AppDbContext db) : IUlgaFirmyRepository
{
    public void Add(UlgaFirmy ulga) => db.Set<UlgaFirmy>().Add(ulga);

    public async Task<UlgaFirmy?> GetAsync(UlgaFirmyId id, CancellationToken cancellationToken) =>
        await db.Set<UlgaFirmy>().FirstOrDefaultAsync(u => u.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UlgaFirmy>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<UlgaFirmy>().ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class StanPoczatkowyRepository(AppDbContext db) : IStanPoczatkowyRepository
{
    public void Add(StanPoczatkowy stan) => db.Set<StanPoczatkowy>().Add(stan);

    public async Task<StanPoczatkowy?> GetAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<StanPoczatkowy>().FirstOrDefaultAsync(s => s.Rok == rok, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StanPoczatkowy>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<StanPoczatkowy>().ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Re-szyfrowanie IBAN-ów rachunków firmy po rotacji DEK tenanta.</summary>
internal sealed class RachunkiFirmyReencryptor(IServiceScopeFactory scopes) : MojeKpir.Application.Security.IReencryptable
{
    public string Name => "firma-rachunek";

    public async Task<int> ReencryptAsync(MojeKpir.Domain.SharedKernel.Primitives.TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<MojeKpir.Application.Tenancy.Abstractions.ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<MojeKpir.Application.Security.IFieldEncryptor>();
        var done = 0;
        foreach (var r in await db.Set<RachunekFirmy>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(r.IbanZaszyfrowany, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new MojeKpir.Application.Security.EncryptionContext(tenant, "firma-rachunek", r.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(r.IbanZaszyfrowany, context, cancellationToken).ConfigureAwait(false);
            r.PodmienSzyfrogram(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
