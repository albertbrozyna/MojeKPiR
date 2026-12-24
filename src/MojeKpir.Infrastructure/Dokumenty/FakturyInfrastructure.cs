using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Infrastructure.Dokumenty;

public static class FakturyInfrastructureExtensions
{
    public static IServiceCollection AddFakturyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IFakturaRepository, FakturaRepository>();
        services.AddScoped<IKatalogNaFakturze, KatalogNaFakturze>();
        return services;
    }
}

internal sealed class FakturaConfiguration : IEntityTypeConfiguration<Faktura>
{
    public void Configure(EntityTypeBuilder<Faktura> builder)
    {
        builder.ToTable("faktury");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.TypDokumentu).HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Numer).HasMaxLength(64);
        builder.Property(x => x.MetodaLiczenia).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.MetodaSumowaniaVat).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.PodstawaZwolnieniaKod).HasMaxLength(32);
        builder.Property(x => x.PodstawaZwolnienia).HasMaxLength(Faktura.MaksymalnaDlugoscPodstawy);
        builder.Property(x => x.Uwagi).HasMaxLength(Faktura.MaksymalnaDlugoscUwag);
        builder.Property(x => x.NettoRazem).HasPrecision(15, 2);
        builder.Property(x => x.VatRazem).HasPrecision(15, 2);
        builder.Property(x => x.BruttoRazem).HasPrecision(15, 2);
        builder.Property(x => x.Sprzedawca).HasColumnType("jsonb").HasConversion(Json<StronaFaktury?>.Konwerter, Json<StronaFaktury?>.Porownywacz);
        builder.Property(x => x.Nabywca).HasColumnType("jsonb").HasConversion(Json<StronaFaktury?>.Konwerter, Json<StronaFaktury?>.Porownywacz);
        builder.Property<List<PozycjaFaktury>>("_pozycje").HasColumnName("pozycje").HasColumnType("jsonb")
            .HasConversion(Json<List<PozycjaFaktury>>.Konwerter, Json<List<PozycjaFaktury>>.Porownywacz).IsRequired();
        builder.Property<List<SumaStawki>>("_podsumowanie").HasColumnName("podsumowanie").HasColumnType("jsonb")
            .HasConversion(Json<List<SumaStawki>>.Konwerter, Json<List<SumaStawki>>.Porownywacz).IsRequired();
        builder.Property(x => x.Korekta).HasColumnType("jsonb").HasConversion(Json<DaneKorektyFaktury?>.Konwerter, Json<DaneKorektyFaktury?>.Porownywacz);
        builder.Property(x => x.Kurs).HasColumnType("jsonb").HasConversion(Json<KursFaktury?>.Konwerter, Json<KursFaktury?>.Porownywacz);
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16).HasDefaultValue(RodzajFaktury.Podstawowa).HasSentinel((RodzajFaktury)0);
        builder.Property(x => x.Zamowienie).HasColumnType("jsonb").HasConversion(Json<DaneZamowienia?>.Konwerter, Json<DaneZamowienia?>.Porownywacz);
        builder.Ignore(x => x.WartoscSprzedazy);
        builder.Ignore(x => x.PodsumowaniePo);
        builder.Ignore(x => x.PodsumowaniePln);
        builder.Ignore(x => x.Pozycje);
        builder.Ignore(x => x.Podsumowanie);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.DataWystawienia, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.KontrahentId });

        // Kolejny numer korekty w łańcuchu: unikalność wyklucza równoległe szkice korekty tej samej faktury.
        builder.HasIndex(x => new { x.TenantId, x.KorygowanaFakturaId, x.NrKorekty }).IsUnique().HasFilter("korygowana_faktura_id IS NOT NULL").HasDatabaseName("ux_faktury_korekta");

        // Kolejny numer dokumentu zamówienia: jeden szkic naraz, więc suma zaliczek nie przekroczy zamówienia; z proformy powstaje najwyżej jeden dokument.
        builder.HasIndex(x => new { x.TenantId, x.ZamowienieId, x.NrWZamowieniu }).IsUnique().HasFilter("zamowienie_id IS NOT NULL").HasDatabaseName("ux_faktury_zamowienie");
        builder.HasIndex(x => new { x.TenantId, x.ProformaId }).IsUnique().HasFilter("proforma_id IS NOT NULL").HasDatabaseName("ux_faktury_proforma");

        // Numer unikalny w typie dokumentu w tenancie (numer nadawany tylko przy wystawieniu).
        builder.HasIndex(x => new { x.TenantId, x.TypDokumentu, x.Numer }).IsUnique().HasFilter("numer IS NOT NULL").HasDatabaseName("ux_faktury_numer");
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

/// <summary>Opt-in faktury do pól własnych: kolumna JSONB <c>pola_wlasne</c> + indeks GIN.</summary>
internal sealed class FakturaCustomFieldsConfiguration : IEntityTypeConfiguration<Faktura>
{
    public void Configure(EntityTypeBuilder<Faktura> builder) => builder.HasCustomFields("ix_faktury_pola_wlasne_gin");
}

internal sealed class FakturaRepository(AppDbContext db) : IFakturaRepository
{
    public void Add(Faktura faktura) => db.Set<Faktura>().Add(faktura);

    public void Remove(Faktura faktura) => db.Set<Faktura>().Remove(faktura);

    public async Task<Faktura?> GetAsync(FakturaId id, CancellationToken cancellationToken) =>
        await db.Set<Faktura>().FirstOrDefaultAsync(f => f.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Faktura>> KorektyAsync(Guid korygowanaFakturaId, CancellationToken cancellationToken) =>
        await db.Set<Faktura>().Where(f => f.KorygowanaFakturaId == korygowanaFakturaId).OrderBy(f => f.NrKorekty).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Faktura>> ZamowienieAsync(Guid zamowienieId, CancellationToken cancellationToken) =>
        await db.Set<Faktura>().Where(f => f.ZamowienieId == zamowienieId).OrderBy(f => f.NrWZamowieniu).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Faktura?> ZProformyAsync(Guid proformaId, CancellationToken cancellationToken) =>
        await db.Set<Faktura>().FirstOrDefaultAsync(f => f.ProformaId == proformaId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Faktura>> SearchAsync(KryteriaFaktur c, CancellationToken cancellationToken)
    {
        var q = db.Set<Faktura>().WithCustomFieldFilters(db, c.PolaWlasne);
        if (c.Status is { } status)
        {
            q = q.Where(f => f.Status == status);
        }

        if (!string.IsNullOrEmpty(c.TypDokumentu))
        {
            q = q.Where(f => f.TypDokumentu == c.TypDokumentu);
        }

        if (c.Od is { } od)
        {
            q = q.Where(f => f.DataWystawienia >= od);
        }

        if (c.Do is { } @do)
        {
            q = q.Where(f => f.DataWystawienia <= @do);
        }

        if (c.KontrahentId is { } kid)
        {
            q = q.Where(f => f.KontrahentId == kid);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = "%" + Escape(c.Fraza) + "%";
            q = q.Where(f => (f.Numer != null && EF.Functions.ILike(f.Numer, wzorzec)) || (f.Uwagi != null && EF.Functions.ILike(f.Uwagi, wzorzec)));
        }

        var uporzadkowane = (c.Sortowanie, c.Malejaco) switch
        {
            ("numer", false) => q.OrderBy(f => f.Numer).ThenBy(f => f.Id),
            ("numer", true) => q.OrderByDescending(f => f.Numer).ThenByDescending(f => f.Id),
            ("brutto", false) => q.OrderBy(f => f.BruttoRazem).ThenBy(f => f.Id),
            ("brutto", true) => q.OrderByDescending(f => f.BruttoRazem).ThenByDescending(f => f.Id),
            ("utworzono", false) => q.OrderBy(f => f.UtworzonoO).ThenBy(f => f.Id),
            ("utworzono", true) => q.OrderByDescending(f => f.UtworzonoO).ThenByDescending(f => f.Id),
            (_, false) => q.OrderBy(f => f.DataWystawienia).ThenBy(f => f.Id),
            _ => q.OrderByDescending(f => f.DataWystawienia).ThenByDescending(f => f.Id),
        };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
