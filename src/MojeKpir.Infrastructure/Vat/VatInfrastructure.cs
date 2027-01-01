using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Vat;
using MojeKpir.Application.Vat.Ue;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Vat;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Vat;

public static class VatInfrastructureExtensions
{
    public static IServiceCollection AddVatInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IVatRepository, VatRepository>();
        services.AddScoped<IWplatyVatRepository, WplatyVatRepository>();
        services.AddScoped<IInformacjaVatUeRepository, InformacjaVatUeRepository>();
        return services;
    }
}

internal sealed class ZapisVatConfiguration : IEntityTypeConfiguration<ZapisVat>
{
    public void Configure(EntityTypeBuilder<ZapisVat> builder)
    {
        builder.ToTable("vat_zapisy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rejestr).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.DokumentTyp).HasMaxLength(16);
        builder.Property(x => x.Numer).HasMaxLength(100);
        builder.Property(x => x.NumerKsef).HasMaxLength(DokumentZakupu.MaksymalnaDlugoscNumeruKsef);
        builder.Property(x => x.Zasada).HasMaxLength(ZapisVat.MaksymalnaDlugoscKodu);
        builder.Property(x => x.PowodOczekiwania).HasMaxLength(ZapisVat.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(ZapisVat.MaksymalnaDlugoscUzasadnienia);
        builder.Property(x => x.NettoRazem).HasPrecision(18, 2);
        builder.Property(x => x.VatRazem).HasPrecision(18, 2);
        builder.Property(x => x.KwotaPodatku).HasPrecision(18, 2);
        builder.Property(x => x.Kontrahent).HasColumnType("jsonb").HasConversion(VatJson<StronaFaktury?>.Konwerter, VatJson<StronaFaktury?>.Porownywacz);
        builder.Property<List<StawkaZapisuVat>>("_stawki").HasColumnName("stawki").HasColumnType("jsonb")
            .HasConversion(VatJson<List<StawkaZapisuVat>>.Konwerter, VatJson<List<StawkaZapisuVat>>.Porownywacz).IsRequired();
        builder.Property(x => x.Oznaczenia).HasColumnType("jsonb").HasConversion(VatJson<OznaczeniaJpkVat>.Konwerter, VatJson<OznaczeniaJpkVat>.Porownywacz).IsRequired();
        builder.Ignore(x => x.Stawki);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.DokumentId, x.Rejestr, x.Rodzaj }).IsUnique().HasDatabaseName("ux_vat_zapisy_dokument");
        builder.HasIndex(x => new { x.TenantId, x.Miesiac });
        builder.HasIndex(x => new { x.TenantId, x.DataVat, x.Id });

        // Oczekujących jest zwykle garstka, a pyta o nie każde wyliczenie okresu.
        builder.HasIndex(x => new { x.TenantId, x.DataVat }).HasFilter("status = 'Oczekujacy'").HasDatabaseName("ix_vat_zapisy_oczekujace");
    }
}

internal sealed class RozliczenieVatConfiguration : IEntityTypeConfiguration<RozliczenieVat>
{
    public void Configure(EntityTypeBuilder<RozliczenieVat> builder)
    {
        builder.ToTable("vat_rozliczenia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.RodzajOkresu).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.DoWplaty).HasPrecision(18, 2);
        builder.Property(x => x.DoPrzeniesienia).HasPrecision(18, 2);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(ZapisVat.MaksymalnaDlugoscUzasadnienia);
        builder.Property(x => x.Kwoty).HasColumnType("jsonb").HasConversion(VatJson<KwotyRozliczeniaVat>.Konwerter, VatJson<KwotyRozliczeniaVat>.Porownywacz).IsRequired();
        builder.Ignore(x => x.Okres);
        builder.Ignore(x => x.DomainEvents);

        // Równoległe zatwierdzenie tego samego okresu: druga próba dostaje konflikt zamiast drugiej wersji.
        builder.HasIndex(x => new { x.TenantId, x.OkresOd, x.Wersja }).IsUnique().HasDatabaseName("ux_vat_rozliczenia_wersja");
    }
}

internal static class VatJson<T>
{
    public static readonly ValueConverter<T, string> Konwerter = new(
        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        s => JsonSerializer.Deserialize<T>(s, (JsonSerializerOptions?)null)!);

    public static readonly ValueComparer<T> Porownywacz = new(
        (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null).GetHashCode(StringComparison.Ordinal),
        v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), (JsonSerializerOptions?)null)!);
}

internal sealed class VatRepository(AppDbContext db) : IVatRepository
{
    public void Add(ZapisVat zapis) => db.Set<ZapisVat>().Add(zapis);

    public void Remove(ZapisVat zapis) => db.Set<ZapisVat>().Remove(zapis);

    public void Add(RozliczenieVat rozliczenie) => db.Set<RozliczenieVat>().Add(rozliczenie);

    public async Task<ZapisVat?> ZapisAsync(ZapisVatId id, CancellationToken cancellationToken) =>
        await db.Set<ZapisVat>().FirstOrDefaultAsync(z => z.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZapisVat>> ZapisyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var szukane = ids.Select(id => new ZapisVatId(id)).ToList();
        return await db.Set<ZapisVat>().Where(z => szukane.Contains(z.Id)).OrderBy(z => z.DataVat).ThenBy(z => z.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ZapisVat>> ZapisyDokumentuAsync(Guid dokumentId, CancellationToken cancellationToken) =>
        await db.Set<ZapisVat>().Where(z => z.DokumentId == dokumentId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZapisVat>> UjeteAsync(DateOnly odMiesiaca, DateOnly doMiesiaca, CancellationToken cancellationToken) =>
        await Ujete(db.Set<ZapisVat>().AsNoTracking(), odMiesiaca, doMiesiaca).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZapisVat>> UjeteDoZmianyAsync(DateOnly odMiesiaca, DateOnly doMiesiaca, CancellationToken cancellationToken) =>
        await Ujete(db.Set<ZapisVat>(), odMiesiaca, doMiesiaca).ToListAsync(cancellationToken).ConfigureAwait(false);

    private static IQueryable<ZapisVat> Ujete(IQueryable<ZapisVat> zapisy, DateOnly odMiesiaca, DateOnly doMiesiaca) =>
        zapisy.Where(z => z.Miesiac >= odMiesiaca && z.Miesiac <= doMiesiaca).OrderBy(z => z.DataVat).ThenBy(z => z.Id);

    public async Task<IReadOnlyList<OczekujacyZapisVat>> OczekujaceAsync(CancellationToken cancellationToken) =>
        await db.Set<ZapisVat>().Where(z => z.Status == StatusZapisuVat.Oczekujacy).Select(z => new OczekujacyZapisVat(z.DataVat, z.PowodOczekiwania)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZapisVat>> SzukajAsync(KryteriaZapisowVat c, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(c);
        var q = db.Set<ZapisVat>().AsNoTracking();
        if (c.Rejestr is { } rejestr)
        {
            q = q.Where(z => z.Rejestr == rejestr);
        }

        if (c.Status is { } status)
        {
            q = q.Where(z => z.Status == status);
        }

        if (c.OdMiesiaca is { } od)
        {
            q = q.Where(z => z.Miesiac >= od);
        }

        if (c.DoMiesiaca is { } @do)
        {
            q = q.Where(z => z.Miesiac <= @do);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = "%" + c.Fraza.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            q = q.Where(z => EF.Functions.ILike(z.Numer, wzorzec) || (z.NumerKsef != null && EF.Functions.ILike(z.NumerKsef, wzorzec)));
        }

        var uporzadkowane = (c.Sortowanie, c.Malejaco) switch
        {
            ("numer", false) => q.OrderBy(z => z.Numer).ThenBy(z => z.Id),
            ("numer", true) => q.OrderByDescending(z => z.Numer).ThenByDescending(z => z.Id),
            ("miesiac", false) => q.OrderBy(z => z.Miesiac).ThenBy(z => z.Id),
            ("miesiac", true) => q.OrderByDescending(z => z.Miesiac).ThenByDescending(z => z.Id),
            (_, false) => q.OrderBy(z => z.DataVat).ThenBy(z => z.Id),
            _ => q.OrderByDescending(z => z.DataVat).ThenByDescending(z => z.Id),
        };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RozliczenieVat>> RozliczeniaAsync(CancellationToken cancellationToken) =>
        await db.Set<RozliczenieVat>().AsNoTracking().OrderBy(r => r.OkresOd).ThenBy(r => r.Wersja).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<(IReadOnlyList<Faktura> Faktury, IReadOnlyList<DokumentZakupu> Zakupy)> BezZapisuAsync(
        DateOnly od, DateOnly @do, int limit, CancellationToken cancellationToken)
    {
        // Kontrakt konwertowany identyfikator ↔ Guid nie tłumaczy się w podzapytaniu, dlatego różnica zbiorów po stronie aplikacji.
        var ujete = await db.Set<ZapisVat>().Where(z => z.DataWystawienia >= od && z.DataWystawienia <= @do).Select(z => z.DokumentId)
            .ToHashSetAsync(cancellationToken).ConfigureAwait(false);
        var idFaktur = await db.Set<Faktura>()
            .Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma && f.DataWystawienia >= od && f.DataWystawienia <= @do)
            .OrderBy(f => f.DataWystawienia).ThenBy(f => f.Id).Select(f => f.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var idZakupow = await db.Set<DokumentZakupu>()
            .Where(d => d.Status == StatusDokumentuZakupu.Zatwierdzony && (d.VatOdliczony != 0m || d.RodzajZagraniczny != null) && d.DataWystawienia >= od && d.DataWystawienia <= @do)
            .OrderBy(d => d.DataWystawienia).ThenBy(d => d.Id).Select(d => d.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var brakujaceFaktury = idFaktur.Where(i => !ujete.Contains(i.Value)).Take(limit).ToList();
        var brakujaceZakupy = idZakupow.Where(i => !ujete.Contains(i.Value)).Take(limit).ToList();
        return (
            await db.Set<Faktura>().AsNoTracking().Where(f => brakujaceFaktury.Contains(f.Id)).ToListAsync(cancellationToken).ConfigureAwait(false),
            await db.Set<DokumentZakupu>().AsNoTracking().Where(d => brakujaceZakupy.Contains(d.Id)).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<(IReadOnlyList<Faktura> Faktury, IReadOnlyList<DokumentZakupu> Zakupy)> PozaEwidencjaAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var faktury = await db.Set<Faktura>().AsNoTracking()
            .Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma
                && (((f.DataSprzedazy ?? f.DataWystawienia) >= od && (f.DataSprzedazy ?? f.DataWystawienia) <= @do) || (f.KorygowanaFakturaId != null && f.DataWystawienia >= od)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var zagraniczne = db.Set<DokumentZakupu>().AsNoTracking().Where(d => d.Status == StatusDokumentuZakupu.Zatwierdzony && d.RodzajZagraniczny != null);
        var zakupy = await zagraniczne.Where(d => (d.DzienObowiazkuVat >= od && d.DzienObowiazkuVat <= @do) || (d.KorygowanyId != null && d.DataWystawienia >= od))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var wczytane = zakupy.Select(d => d.Id).ToHashSet();
        var pierwotne = zakupy.Where(d => d.KorygowanyId is not null).Select(d => new DokumentZakupuId(d.KorygowanyId!.Value)).Where(i => !wczytane.Contains(i)).Distinct().ToList();
        if (pierwotne.Count > 0)
        {
            zakupy.AddRange(await zagraniczne.Where(d => pierwotne.Contains(d.Id)).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        var dokumenty = faktury.Select(f => f.Id.Value).Concat(zakupy.Select(d => d.Id.Value)).ToList();
        var ujete = await db.Set<ZapisVat>().Where(z => dokumenty.Contains(z.DokumentId)).Select(z => z.DokumentId).ToHashSetAsync(cancellationToken).ConfigureAwait(false);
        return ([.. faktury.Where(f => !ujete.Contains(f.Id.Value))], [.. zakupy.Where(d => !ujete.Contains(d.Id.Value))]);
    }

    public async Task<IReadOnlyList<Faktura>> SprzedazAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken) =>
        await db.Set<Faktura>().AsNoTracking()
            .Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma
                && (f.DataSprzedazy ?? f.DataWystawienia) >= od && (f.DataSprzedazy ?? f.DataWystawienia) <= @do)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
