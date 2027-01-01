using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Infrastructure.Dokumenty;

public static class ZakupyInfrastructureExtensions
{
    public static IServiceCollection AddZakupyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IDokumentZakupuRepository, DokumentZakupuRepository>();
        services.AddScoped<IKategoriaKosztuRepository, KategoriaKosztuRepository>();
        return services;
    }
}

internal sealed class DokumentZakupuConfiguration : IEntityTypeConfiguration<DokumentZakupu>
{
    public void Configure(EntityTypeBuilder<DokumentZakupu> builder)
    {
        builder.ToTable("dokumenty_zakupu");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.TypDokumentu).HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.NumerObcy).HasMaxLength(DokumentZakupu.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.NumerNormalny).HasMaxLength(DokumentZakupu.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.NumerKsef).HasMaxLength(DokumentZakupu.MaksymalnaDlugoscNumeruKsef);
        builder.Property(x => x.DostawcaNip).HasMaxLength(DokumentZakupu.MaksymalnaDlugoscNip);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.Uwagi).HasMaxLength(Faktura.MaksymalnaDlugoscUwag);
        builder.Property(x => x.PowodAnulowania).HasMaxLength(DokumentZakupu.MaksymalnaDlugoscPowodu);
        builder.Property(x => x.NettoRazem).HasPrecision(15, 2);
        builder.Property(x => x.VatRazem).HasPrecision(15, 2);
        builder.Property(x => x.BruttoRazem).HasPrecision(15, 2);
        builder.Property(x => x.VatOdliczony).HasPrecision(18, 2);
        builder.Property(x => x.KosztRazem).HasPrecision(18, 2);
        builder.Property(x => x.Dostawca).HasColumnType("jsonb").HasConversion(Json<StronaFaktury?>.Konwerter, Json<StronaFaktury?>.Porownywacz);
        builder.Property(x => x.Kurs).HasColumnType("jsonb").HasConversion(Json<KursFaktury?>.Konwerter, Json<KursFaktury?>.Porownywacz);
        builder.Property(x => x.RodzajZagraniczny).HasMaxLength(32);
        builder.Property(x => x.FormaZaplaty).HasMaxLength(DokumentZakupu.MaksymalnaDlugoscFormyZaplaty);
        builder.Property(x => x.VatNalezny).HasPrecision(18, 2);
        builder.Property(x => x.KursVat).HasColumnType("jsonb").HasConversion(Json<KursFaktury?>.Konwerter, Json<KursFaktury?>.Porownywacz);
        builder.Property(x => x.Korekta).HasColumnType("jsonb").HasConversion(Json<KorektaZakupu?>.Konwerter, Json<KorektaZakupu?>.Porownywacz);
        builder.Property(x => x.DowodWewnetrzny).HasColumnType("jsonb").HasConversion(Json<DowodWewnetrzny?>.Konwerter, Json<DowodWewnetrzny?>.Porownywacz);
        builder.Property<List<PozycjaZakupu>>("_pozycje").HasColumnName("pozycje").HasColumnType("jsonb")
            .HasConversion(Json<List<PozycjaZakupu>>.Konwerter, Json<List<PozycjaZakupu>>.Porownywacz).IsRequired();
        builder.Ignore(x => x.Pozycje);
        builder.Ignore(x => x.Koszty);
        builder.Ignore(x => x.DataKosztu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.DataWystawienia, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.KontrahentId });
        builder.HasIndex(x => new { x.TenantId, x.NumerNormalny });
        builder.HasIndex(x => new { x.TenantId, x.KorygowanyId }).HasFilter("korygowany_id IS NOT NULL");

        // Twarde duplikaty także przy równoległym zatwierdzaniu; szkice i dokumenty anulowane nie blokują.
        builder.HasIndex(x => new { x.TenantId, x.DostawcaNip, x.NumerNormalny, x.Rok }).IsUnique()
            .HasFilter("status = 'Zatwierdzony' AND dostawca_nip IS NOT NULL").HasDatabaseName("ux_dokumenty_zakupu_numer");
        builder.HasIndex(x => new { x.TenantId, x.NumerKsef }).IsUnique()
            .HasFilter("status = 'Zatwierdzony' AND numer_ksef IS NOT NULL").HasDatabaseName("ux_dokumenty_zakupu_ksef");
    }

    private static class Json<T>
    {
        public static readonly ValueConverter<T, string> Konwerter = new(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
            s => JsonSerializer.Deserialize<T>(s, (JsonSerializerOptions?)null)!);

        public static readonly ValueComparer<T> Porownywacz = new(
            (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null).GetHashCode(StringComparison.Ordinal),
            v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), (JsonSerializerOptions?)null)!);
    }
}

/// <summary>Opt-in dokumentu zakupu do pól własnych: kolumna JSONB <c>pola_wlasne</c> + indeks GIN.</summary>
internal sealed class DokumentZakupuCustomFieldsConfiguration : IEntityTypeConfiguration<DokumentZakupu>
{
    public void Configure(EntityTypeBuilder<DokumentZakupu> builder) => builder.HasCustomFields("ix_dokumenty_zakupu_pola_wlasne_gin");
}

internal sealed class KategoriaKosztuConfiguration : IEntityTypeConfiguration<KategoriaKosztu>
{
    public void Configure(EntityTypeBuilder<KategoriaKosztu> builder)
    {
        builder.ToTable("kategorie_kosztow");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kod).HasMaxLength(KategoriaKosztu.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Nazwa).HasConversion(v => v.ToStorage(), s => LocalizedText.Parse(s)).HasMaxLength(4000);
        builder.Property(x => x.PoleKpir).HasMaxLength(KategoriaKosztu.MaksymalnaDlugoscPola);
        builder.Property(x => x.ProcentVat).HasPrecision(5, 2);
        builder.Property(x => x.ProcentKup).HasPrecision(5, 2);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Kod }).IsUnique().HasDatabaseName("ux_kategorie_kosztow_kod");
    }
}

internal sealed class KategoriaKosztuRepository(AppDbContext db) : IKategoriaKosztuRepository
{
    public void Add(KategoriaKosztu kategoria) => db.Set<KategoriaKosztu>().Add(kategoria);

    public void Remove(KategoriaKosztu kategoria) => db.Set<KategoriaKosztu>().Remove(kategoria);

    public async Task<KategoriaKosztu?> GetAsync(KategoriaKosztuId id, CancellationToken cancellationToken) =>
        await db.Set<KategoriaKosztu>().FirstOrDefaultAsync(k => k.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<KategoriaKosztu>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<KategoriaKosztu>().OrderBy(k => k.Kod).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class DokumentZakupuRepository(AppDbContext db) : IDokumentZakupuRepository
{
    private const int MaksPodobnych = 50;

    public void Add(DokumentZakupu dokument) => db.Set<DokumentZakupu>().Add(dokument);

    public void Remove(DokumentZakupu dokument) => db.Set<DokumentZakupu>().Remove(dokument);

    public async Task<DokumentZakupu?> GetAsync(DokumentZakupuId id, CancellationToken cancellationToken) =>
        await db.Set<DokumentZakupu>().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DokumentZakupu>> KorektyAsync(Guid korygowanyId, CancellationToken cancellationToken) =>
        await db.Set<DokumentZakupu>().AsNoTracking().Where(d => d.KorygowanyId == korygowanyId && d.Status != StatusDokumentuZakupu.Anulowany)
            .OrderBy(d => d.DataWystawienia).ThenBy(d => d.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DokumentZakupu>> PodobneAsync(DokumentZakupu dokument, CancellationToken cancellationToken)
    {
        // Numer i numer KSeF wybierane osobno od kwoty: limit wierszy o tej samej kwocie nie może ukryć twardego duplikatu.
        var id = dokument.Id;
        var inne = db.Set<DokumentZakupu>().AsNoTracking().Where(d => d.Id != id && d.Status != StatusDokumentuZakupu.Anulowany);
        var ksef = dokument.NumerKsef;
        var numer = dokument.NumerNormalny;
        var nip = dokument.DostawcaNip;
        var poNumerze = await inne.Where(d => (d.NumerNormalny == numer && d.DostawcaNip == nip) || (ksef != null && d.NumerKsef == ksef))
            .OrderByDescending(d => d.UtworzonoO).Take(MaksPodobnych).ToListAsync(cancellationToken).ConfigureAwait(false);
        var od = dokument.DataWystawienia.AddDays(-DuplikatKwoty.MaksOdstepDni);
        var @do = dokument.DataWystawienia.AddDays(DuplikatKwoty.MaksOdstepDni);
        var brutto = dokument.BruttoRazem;
        var poKwocie = await inne.Where(d => d.BruttoRazem == brutto && d.DataWystawienia >= od && d.DataWystawienia <= @do)
            .OrderByDescending(d => d.UtworzonoO).Take(MaksPodobnych).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. poNumerze.Concat(poKwocie).DistinctBy(d => d.Id)];
    }

    public async Task<IReadOnlyList<DokumentZakupu>> SearchAsync(KryteriaZakupow c, CancellationToken cancellationToken)
    {
        var q = db.Set<DokumentZakupu>().WithCustomFieldFilters(db, c.PolaWlasne);
        if (c.Status is { } status)
        {
            q = q.Where(d => d.Status == status);
        }

        if (!string.IsNullOrEmpty(c.TypDokumentu))
        {
            q = q.Where(d => d.TypDokumentu == c.TypDokumentu);
        }

        if (c.Od is { } od)
        {
            q = q.Where(d => d.DataWystawienia >= od);
        }

        if (c.Do is { } @do)
        {
            q = q.Where(d => d.DataWystawienia <= @do);
        }

        if (c.KontrahentId is { } kid)
        {
            q = q.Where(d => d.KontrahentId == kid);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = "%" + Escape(c.Fraza) + "%";
            q = q.Where(d => EF.Functions.ILike(d.NumerObcy, wzorzec) || (d.Uwagi != null && EF.Functions.ILike(d.Uwagi, wzorzec))
                || (d.DostawcaNip != null && EF.Functions.ILike(d.DostawcaNip, wzorzec)));
        }

        var uporzadkowane = (c.Sortowanie, c.Malejaco) switch
        {
            ("numerObcy", false) => q.OrderBy(d => d.NumerObcy).ThenBy(d => d.Id),
            ("numerObcy", true) => q.OrderByDescending(d => d.NumerObcy).ThenByDescending(d => d.Id),
            ("brutto", false) => q.OrderBy(d => d.BruttoRazem).ThenBy(d => d.Id),
            ("brutto", true) => q.OrderByDescending(d => d.BruttoRazem).ThenByDescending(d => d.Id),
            ("utworzono", false) => q.OrderBy(d => d.UtworzonoO).ThenBy(d => d.Id),
            ("utworzono", true) => q.OrderByDescending(d => d.UtworzonoO).ThenByDescending(d => d.Id),
            (_, false) => q.OrderBy(d => d.DataWystawienia).ThenBy(d => d.Id),
            _ => q.OrderByDescending(d => d.DataWystawienia).ThenByDescending(d => d.Id),
        };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
