using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Pojazdy;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Infrastructure.Kpir;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Infrastructure.Pojazdy;

public static class PojazdyInfrastructureExtensions
{
    public static IServiceCollection AddPojazdyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IPojazdRepository, PojazdRepository>();
        return services;
    }
}

internal sealed class PojazdConfiguration : IEntityTypeConfiguration<Pojazd>
{
    private static readonly JsonSerializerOptions BezWyliczonych = new() { IgnoreReadOnlyProperties = true };

    public void Configure(EntityTypeBuilder<Pojazd> builder)
    {
        builder.ToTable("pojazdy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.NumerRejestracyjny).HasMaxLength(Pojazd.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.Marka).HasMaxLength(Pojazd.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Model).HasMaxLength(Pojazd.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Rodzaj).HasMaxLength(Pojazd.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Tytul).HasMaxLength(Pojazd.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Naped).HasMaxLength(Pojazd.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Wartosc).HasPrecision(15, 2);
        builder.Property(x => x.WartoscUbezpieczenia).HasPrecision(15, 2);
        builder.Property(x => x.VatNabycia).HasPrecision(15, 2);
        builder.Property(x => x.Uwagi).HasMaxLength(Pojazd.MaksymalnaDlugoscUwag);
        builder.Property(x => x.Leasing).HasColumnType("jsonb")
            .HasConversion(u => JsonSerializer.Serialize(u, BezWyliczonych), s => JsonSerializer.Deserialize<UmowaLeasingu>(s, BezWyliczonych));
        builder.Property<List<OkresUzytkowania>>("_okresy").HasColumnName("okresy").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<OkresUzytkowania>(), JsonbLista.Porownywacz<OkresUzytkowania>()).IsRequired();
        builder.Property<List<ZamkniecieEwidencji>>("_zamkniecia").HasColumnName("zamkniecia").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<ZamkniecieEwidencji>(), JsonbLista.Porownywacz<ZamkniecieEwidencji>()).IsRequired();
        builder.Ignore(x => x.Okresy);
        builder.Ignore(x => x.Zamkniecia);
        builder.Ignore(x => x.Nazwa);
        builder.Ignore(x => x.Uzywany);
        builder.Ignore(x => x.BiezacaEwidencja);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.NumerRejestracyjny }).IsUnique().HasFilter("data_do IS NULL").HasDatabaseName("ux_pojazdy_uzywany_numer");
        builder.HasIndex(x => new { x.TenantId, x.SrodekTrwalyId }).IsUnique().HasFilter("srodek_trwaly_id IS NOT NULL").HasDatabaseName("ux_pojazdy_srodek_trwaly");
        builder.HasCustomFields("ix_pojazdy_pola_wlasne_gin");
    }
}

internal sealed class PrzejazdConfiguration : IEntityTypeConfiguration<Przejazd>
{
    public void Configure(EntityTypeBuilder<Przejazd> builder)
    {
        builder.ToTable("pojazdy_przejazdy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Cel).HasMaxLength(Przejazd.MaksymalnaDlugoscCelu);
        builder.Property(x => x.Trasa).HasMaxLength(Przejazd.MaksymalnaDlugoscTrasy);
        builder.Property(x => x.Kierowca).HasMaxLength(Przejazd.MaksymalnaDlugoscKierowcy);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Pojazd>().WithMany().HasForeignKey(x => x.PojazdId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.PojazdId, x.Data });
    }
}

internal sealed class KorektaVatPojazduConfiguration : IEntityTypeConfiguration<KorektaVatPojazdu>
{
    public void Configure(EntityTypeBuilder<KorektaVatPojazdu> builder)
    {
        builder.ToTable("pojazdy_korekty_vat");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kwota).HasPrecision(15, 2);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Pojazd>().WithMany().HasForeignKey(x => x.PojazdId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.PojazdId, x.Miesiac });
    }
}

internal sealed class PojazdRepository(AppDbContext db) : IPojazdRepository
{
    public void Add(Pojazd pojazd) => db.Set<Pojazd>().Add(pojazd);

    public void Remove(Pojazd pojazd) => db.Set<Pojazd>().Remove(pojazd);

    public async Task<Pojazd?> GetAsync(PojazdId id, CancellationToken cancellationToken) =>
        await db.Set<Pojazd>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Pojazd>> ListAsync(bool? uzywane, CancellationToken cancellationToken) =>
        await db.Set<Pojazd>().AsNoTracking().Where(p => uzywane == null || (p.DataDo == null) == uzywane).OrderBy(p => p.Marka).ThenBy(p => p.Model).ThenBy(p => p.NumerRejestracyjny)
            .Take(1000).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(KorektaVatPojazdu korekta) => db.Set<KorektaVatPojazdu>().Add(korekta);

    public async Task<IReadOnlyList<KorektaVatPojazdu>> KorektyVatAsync(PojazdId pojazd, CancellationToken cancellationToken) =>
        await db.Set<KorektaVatPojazdu>().AsNoTracking().Where(k => k.PojazdId == pojazd).OrderBy(k => k.Miesiac).ThenBy(k => k.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Przejazd przejazd) => db.Set<Przejazd>().Add(przejazd);

    public void Remove(Przejazd przejazd) => db.Set<Przejazd>().Remove(przejazd);

    public async Task<Przejazd?> PrzejazdAsync(PojazdId pojazd, PrzejazdId id, CancellationToken cancellationToken) =>
        await db.Set<Przejazd>().FirstOrDefaultAsync(p => p.Id == id && p.PojazdId == pojazd, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Przejazd>> PrzejazdyAsync(PojazdId pojazd, DateOnly? od, DateOnly? @do, CancellationToken cancellationToken) =>
        await db.Set<Przejazd>().AsNoTracking().Where(p => p.PojazdId == pojazd && (od == null || p.Data >= od) && (@do == null || p.Data <= @do))
            .OrderBy(p => p.Data).ThenBy(p => p.UtworzonoO).ThenBy(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DokumentZakupu>> WydatkiAsync(PojazdId pojazd, DateOnly? od, DateOnly? @do, CancellationToken cancellationToken)
    {
        var wzor = JsonSerializer.Serialize(new[] { new { Przypisanie = new { ObiektId = pojazd.Value } } });
        return await db.Set<DokumentZakupu>().FromSql($"SELECT *, xmin FROM dokumenty_zakupu WHERE pozycje @> {wzor}::jsonb").AsNoTracking()
            .Where(d => (od == null || d.DataWystawienia >= od) && (@do == null || d.DataWystawienia <= @do))
            .OrderBy(d => d.DataWystawienia).ThenBy(d => d.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
