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
