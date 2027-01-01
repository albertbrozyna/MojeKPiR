using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Rozrachunki;

public static class RozrachunkiInfrastructureExtensions
{
    public static IServiceCollection AddRozrachunkiInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IRozrachunkiRepository, RozrachunkiRepository>();
        services.AddScoped<IRozniceKursoweRepository, RozniceKursoweRepository>();
        services.AddScoped<IWindykacjaRepository, WindykacjaRepository>();
        return services;
    }
}

internal sealed class RozrachunekConfiguration : IEntityTypeConfiguration<Rozrachunek>
{
    public void Configure(EntityTypeBuilder<Rozrachunek> builder)
    {
        builder.ToTable("rozrachunki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Zrodlo).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Numer).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.KontrahentNazwa).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.KontrahentNip).HasMaxLength(50);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.Rozliczono).HasPrecision(18, 2);
        builder.Property(x => x.Saldo).HasPrecision(18, 2);
        builder.Property(x => x.Uwagi).HasMaxLength(Rozrachunek.MaksymalnaDlugoscUwag);
        builder.Ignore(x => x.Status);
        builder.Ignore(x => x.DomainEvents);
        builder.HasMany(x => x.Zmiany).WithOne().HasForeignKey(z => z.RozrachunekId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Zmiany).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        builder.HasIndex(x => new { x.TenantId, x.DokumentId }).IsUnique().HasDatabaseName("ux_rozrachunki_dokument");
        builder.HasIndex(x => new { x.TenantId, x.Termin, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.KontrahentId });
    }
}

internal sealed class ZmianaRozrachunkuConfiguration : IEntityTypeConfiguration<ZmianaRozrachunku>
{
    public void Configure(EntityTypeBuilder<ZmianaRozrachunku> builder)
    {
        builder.ToTable("rozrachunki_zmiany");
        builder.HasKey(x => new { x.RozrachunekId, x.DokumentId });
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.DokumentId).ValueGeneratedNever();
        builder.Property(x => x.Numer).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.Kwota).HasPrecision(18, 2);

        // Jedna korekta zmienia tylko jeden rozrachunek.
        builder.HasIndex(x => new { x.TenantId, x.DokumentId }).IsUnique().HasDatabaseName("ux_rozrachunki_zmiany_dokument");
    }
}

internal sealed class PlatnoscConfiguration : IEntityTypeConfiguration<Platnosc>
{
    public void Configure(EntityTypeBuilder<Platnosc> builder)
    {
        builder.ToTable("platnosci");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kierunek).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Zrodlo).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.Rozliczono).HasPrecision(18, 2);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.Kurs).HasPrecision(18, Platnosc.MiejscaKursu);
        builder.Property(x => x.Forma).HasMaxLength(Platnosc.MaksymalnaDlugoscFormy);
        builder.Property(x => x.KontrahentNazwa).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Opis).HasMaxLength(Platnosc.MaksymalnaDlugoscOpisu);
        builder.Property(x => x.PowodAnulowania).HasMaxLength(Platnosc.MaksymalnaDlugoscOpisu);
        builder.Ignore(x => x.Nierozliczono);
        builder.Ignore(x => x.DomainEvents);
        builder.HasMany(x => x.Alokacje).WithOne().HasForeignKey(a => a.PlatnoscId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Alokacje).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        builder.HasIndex(x => new { x.TenantId, x.Data, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.KompensataId });
    }
}

internal sealed class AlokacjaPlatnosciConfiguration : IEntityTypeConfiguration<AlokacjaPlatnosci>
{
    public void Configure(EntityTypeBuilder<AlokacjaPlatnosci> builder)
    {
        builder.ToTable("platnosci_alokacje");
        builder.HasKey(x => new { x.PlatnoscId, x.RozrachunekId });
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.HasOne<Rozrachunek>().WithMany().HasForeignKey(x => x.RozrachunekId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RozrachunkiRepository(AppDbContext db) : IRozrachunkiRepository
{
    public void Add(Rozrachunek rozrachunek) => db.Set<Rozrachunek>().Add(rozrachunek);

    public void Add(Platnosc platnosc) => db.Set<Platnosc>().Add(platnosc);

    public async Task<Rozrachunek?> RozrachunekAsync(RozrachunekId id, CancellationToken cancellationToken) =>
        await db.Set<Rozrachunek>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Rozrachunek>> RozrachunkiAsync(IReadOnlyCollection<RozrachunekId> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.Set<Rozrachunek>().Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    // Najpierw dodane w tej samej operacji (jeszcze niezapisane), potem baza.
    public async Task<Rozrachunek?> DokumentuAsync(Guid dokumentId, CancellationToken cancellationToken) =>
        db.Set<Rozrachunek>().Local.FirstOrDefault(r => r.DokumentId == dokumentId)
        ?? await db.Set<Rozrachunek>().FirstOrDefaultAsync(r => r.DokumentId == dokumentId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Rozrachunek>> OtwarteAsync(Guid? kontrahentId, CancellationToken cancellationToken)
    {
        var q = db.Set<Rozrachunek>().Where(r => r.Saldo != 0m);
        if (kontrahentId is { } k)
        {
            q = q.Where(r => r.KontrahentId == k);
        }

        return await q.OrderBy(r => r.Termin ?? r.DataDokumentu).ThenBy(r => r.DataDokumentu).ThenBy(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<(Rozrachunek Rozrachunek, decimal Saldo)>> OtwarteNaDzienAsync(RodzajRozrachunku rodzaj, DateOnly dzien, CancellationToken cancellationToken)
    {
        // Saldo różne od dzisiejszego mają tylko rozrachunki, w których coś wydarzyło się po tym dniu.
        var kandydaci = db.Set<Rozrachunek>().AsNoTracking().Where(r => r.Rodzaj == rodzaj
            && (r.Saldo != 0m || r.DataDokumentu > dzien || r.Zmiany.Any(z => z.Data > dzien)
                || db.Set<Platnosc>().Any(p => !p.Anulowana && p.Data > dzien && p.Alokacje.Any(a => a.RozrachunekId == r.Id))));
        var rozrachunki = await kandydaci.OrderBy(r => r.Termin ?? r.DataDokumentu).ThenBy(r => r.DataDokumentu).ThenBy(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var platnosci = await db.Set<Platnosc>().AsNoTracking()
            .Where(p => !p.Anulowana && p.Data <= dzien && p.Alokacje.Any(a => kandydaci.Any(r => r.Id == a.RozrachunekId))).ToListAsync(cancellationToken).ConfigureAwait(false);
        var wedlugRozrachunku = platnosci.SelectMany(p => p.Alokacje.Select(a => (a.RozrachunekId, Platnosc: p))).ToLookup(x => x.RozrachunekId, x => x.Platnosc);
        return [.. rozrachunki.Select(r => (r, r.SaldoNaDzien(dzien, wedlugRozrachunku[r.Id]))).Where(x => x.Item2 != 0m)];
    }

    public async Task<Platnosc?> PlatnoscAsync(PlatnoscId id, CancellationToken cancellationToken) =>
        await db.Set<Platnosc>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Platnosc>> PlatnosciRozrachunkuAsync(RozrachunekId id, CancellationToken cancellationToken) =>
        await db.Set<Platnosc>().AsNoTracking().Where(p => p.Alokacje.Any(a => a.RozrachunekId == id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Platnosc>> KompensataAsync(Guid kompensataId, CancellationToken cancellationToken) =>
        await db.Set<Platnosc>().Where(p => p.KompensataId == kompensataId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Rozrachunek>> SzukajAsync(KryteriaRozrachunkow kryteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kryteria);
        var c = kryteria;
        var q = db.Set<Rozrachunek>().AsNoTracking();
        if (c.Rodzaj is { } rodzaj)
        {
            q = q.Where(r => r.Rodzaj == rodzaj);
        }

        if (c.Otwarte is { } otwarte)
        {
            q = q.Where(r => (r.Saldo != 0m) == otwarte);
        }

        if (c.PrzeterminowaneNa is { } dzien)
        {
            q = q.Where(r => r.Saldo > 0m && r.Termin < dzien);
        }

        if (c.KontrahentId is { } kontrahent)
        {
            q = q.Where(r => r.KontrahentId == kontrahent);
        }

        if (c.DokumentId is { } dokument)
        {
            q = q.Where(r => r.DokumentId == dokument || r.Zmiany.Any(z => z.DokumentId == dokument));
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = Wzorzec(c.Fraza);
            q = q.Where(r => EF.Functions.ILike(r.Numer, wzorzec) || (r.KontrahentNazwa != null && EF.Functions.ILike(r.KontrahentNazwa, wzorzec))
                || (r.KontrahentNip != null && EF.Functions.ILike(r.KontrahentNip, wzorzec)));
        }

        var uporzadkowane = (c.Sortowanie, c.Malejaco) switch
        {
            ("numer", false) => q.OrderBy(r => r.Numer).ThenBy(r => r.Id),
            ("numer", true) => q.OrderByDescending(r => r.Numer).ThenByDescending(r => r.Id),
            ("saldo", false) => q.OrderBy(r => r.Saldo).ThenBy(r => r.Id),
            ("saldo", true) => q.OrderByDescending(r => r.Saldo).ThenByDescending(r => r.Id),
            ("dataDokumentu", false) => q.OrderBy(r => r.DataDokumentu).ThenBy(r => r.Id),
            ("dataDokumentu", true) => q.OrderByDescending(r => r.DataDokumentu).ThenByDescending(r => r.Id),
            (_, false) => q.OrderBy(r => r.Termin).ThenBy(r => r.Id),
            _ => q.OrderByDescending(r => r.Termin).ThenByDescending(r => r.Id),
        };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Platnosc>> SzukajAsync(KryteriaPlatnosci kryteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kryteria);
        var c = kryteria;
        var q = db.Set<Platnosc>().AsNoTracking();
        if (c.Kierunek is { } kierunek)
        {
            q = q.Where(p => p.Kierunek == kierunek);
        }

        if (c.Nierozliczone is { } nierozliczone)
        {
            q = q.Where(p => (!p.Anulowana && p.Kwota > p.Rozliczono) == nierozliczone);
        }

        if (c.Od is { } od)
        {
            q = q.Where(p => p.Data >= od);
        }

        if (c.Do is { } @do)
        {
            q = q.Where(p => p.Data <= @do);
        }

        if (c.KontrahentId is { } kontrahent)
        {
            q = q.Where(p => p.KontrahentId == kontrahent);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = Wzorzec(c.Fraza);
            q = q.Where(p => (p.KontrahentNazwa != null && EF.Functions.ILike(p.KontrahentNazwa, wzorzec)) || (p.Opis != null && EF.Functions.ILike(p.Opis, wzorzec)));
        }

        var uporzadkowane = (c.Sortowanie, c.Malejaco) switch
        {
            ("kwota", false) => q.OrderBy(p => p.Kwota).ThenBy(p => p.Id),
            ("kwota", true) => q.OrderByDescending(p => p.Kwota).ThenByDescending(p => p.Id),
            (_, false) => q.OrderBy(p => p.Data).ThenBy(p => p.Id),
            _ => q.OrderByDescending(p => p.Data).ThenByDescending(p => p.Id),
        };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(IReadOnlyList<Faktura> Faktury, IReadOnlyList<DokumentZakupu> Zakupy)> BezRozrachunkuAsync(
        DateOnly od, DateOnly @do, int limit, CancellationToken cancellationToken)
    {
        // Konwertowany identyfikator ↔ Guid nie tłumaczy się w podzapytaniu, dlatego różnica zbiorów po stronie aplikacji.
        var ujete = await db.Set<Rozrachunek>().Where(r => r.DokumentId != null).Select(r => r.DokumentId!.Value).ToHashSetAsync(cancellationToken).ConfigureAwait(false);
        ujete.UnionWith(await db.Set<ZmianaRozrachunku>().Select(z => z.DokumentId).ToListAsync(cancellationToken).ConfigureAwait(false));
        var idFaktur = await db.Set<Faktura>()
            .Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma && f.DataWystawienia >= od && f.DataWystawienia <= @do)
            .OrderBy(f => f.KorygowanaFakturaId != null).ThenBy(f => f.DataWystawienia).ThenBy(f => f.Id).Select(f => f.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var idZakupow = await db.Set<DokumentZakupu>()
            .Where(d => d.Status == StatusDokumentuZakupu.Zatwierdzony && d.DowodWewnetrzny == null && d.DataWystawienia >= od && d.DataWystawienia <= @do)
            .OrderBy(d => d.KorygowanyId != null).ThenBy(d => d.DataWystawienia).ThenBy(d => d.Id).Select(d => d.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var brakujaceFaktury = idFaktur.Where(i => !ujete.Contains(i.Value)).Take(limit).ToList();
        var brakujaceZakupy = idZakupow.Where(i => !ujete.Contains(i.Value)).Take(limit).ToList();
        return (
            await db.Set<Faktura>().AsNoTracking().Where(f => brakujaceFaktury.Contains(f.Id)).OrderBy(f => f.KorygowanaFakturaId != null).ThenBy(f => f.DataWystawienia)
                .ToListAsync(cancellationToken).ConfigureAwait(false),
            await db.Set<DokumentZakupu>().AsNoTracking().Where(d => brakujaceZakupy.Contains(d.Id)).OrderBy(d => d.KorygowanyId != null).ThenBy(d => d.DataWystawienia)
                .ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    internal static string Wzorzec(string fraza) =>
        "%" + fraza.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
}
