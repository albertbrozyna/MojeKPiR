using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kalendarz;

public static class KalendarzInfrastructureExtensions
{
    public static IServiceCollection AddKalendarzInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ITerminWlasnyRepository, TerminWlasnyRepository>();
        services.AddScoped<IUstawienieZrodlaRepository, UstawienieZrodlaRepository>();
        services.AddScoped<IWykonanieTerminuRepository, WykonanieTerminuRepository>();
        services.AddSingleton<IDniWolneZrodlo, DniWolneZRegul>();
        services.AddScoped<IPowiadomienieRepository, PowiadomienieRepository>();
        services.AddScoped<IPreferencjePowiadomienRepository, PreferencjePowiadomienRepository>();
        return services;
    }
}

internal static class KalendarzConversions
{
    public static readonly ValueComparer<IReadOnlyList<string>> StringList = new(
        (a, b) => a != null && b != null && a.SequenceEqual(b), v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode(StringComparison.Ordinal))), v => v.ToList());

    public static readonly ValueComparer<IReadOnlyList<int>> IntList = new(
        (a, b) => a != null && b != null && a.SequenceEqual(b), v => v.Aggregate(0, HashCode.Combine), v => v.ToList());
}

internal sealed class TerminWlasnyConfiguration : IEntityTypeConfiguration<TerminWlasny>
{
    public void Configure(EntityTypeBuilder<TerminWlasny> builder)
    {
        builder.ToTable("kalendarz_terminy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Tytul).HasMaxLength(ReguliKalendarza.MaksTytul);
        builder.Property(x => x.Opis).HasMaxLength(ReguliKalendarza.MaksOpis);
        builder.Property(x => x.Czestotliwosc).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Przesuniecie).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.PrzypomnijDniWczesniej)
            .HasConversion(v => string.Join(' ', v), v => v.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(), KalendarzConversions.IntList)
            .HasMaxLength(ReguliKalendarza.MaksPrzypomnien * 4);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Data }).HasDatabaseName("ix_kalendarz_terminy_data");
    }
}

internal sealed class UstawienieZrodlaTerminowConfiguration : IEntityTypeConfiguration<UstawienieZrodlaTerminow>
{
    public void Configure(EntityTypeBuilder<UstawienieZrodlaTerminow> builder)
    {
        builder.ToTable("kalendarz_zrodla_ustawienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kod).HasMaxLength(ReguliKalendarza.MaksKodZrodla);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Kod }).IsUnique().HasDatabaseName("ux_kalendarz_zrodla_ustawienia_kod");
    }
}

internal sealed class WykonanieTerminuConfiguration : IEntityTypeConfiguration<WykonanieTerminu>
{
    public void Configure(EntityTypeBuilder<WykonanieTerminu> builder)
    {
        builder.ToTable("kalendarz_wykonane");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Klucz).HasMaxLength(WykonanieTerminu.MaksKlucz);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Klucz }).IsUnique().HasDatabaseName("ux_kalendarz_wykonane_klucz");
    }
}

internal sealed class PowiadomienieConfiguration : IEntityTypeConfiguration<Powiadomienie>
{
    public void Configure(EntityTypeBuilder<Powiadomienie> builder)
    {
        builder.ToTable("powiadomienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Typ).HasMaxLength(ReguliPowiadomien.MaksTyp);
        builder.Property(x => x.Tytul).HasMaxLength(ReguliPowiadomien.MaksTytul);
        builder.Property(x => x.Tresc).HasMaxLength(ReguliPowiadomien.MaksTresc);
        builder.Property(x => x.Poziom).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Link).HasMaxLength(ReguliPowiadomien.MaksLink);
        builder.Property(x => x.KluczDedup).HasMaxLength(ReguliPowiadomien.MaksKlucz);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.UserId, x.UtworzonoO }).HasDatabaseName("ix_powiadomienia_uzytkownik");
        builder.HasIndex(x => new { x.TenantId, x.UserId, x.KluczDedup }).IsUnique().HasDatabaseName("ux_powiadomienia_dedup");
    }
}

internal sealed class PreferencjePowiadomienConfiguration : IEntityTypeConfiguration<PreferencjePowiadomien>
{
    public void Configure(EntityTypeBuilder<PreferencjePowiadomien> builder)
    {
        builder.ToTable("powiadomienia_preferencje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kanaly)
            .HasConversion(v => string.Join(' ', v), v => v.Split(' ', StringSplitOptions.RemoveEmptyEntries), KalendarzConversions.StringList)
            .HasMaxLength(ReguliPowiadomien.MaksKanalow * (ReguliPowiadomien.MaksTyp + 1));
        builder.Property(x => x.WyciszoneTypy)
            .HasConversion(v => string.Join(' ', v), v => v.Split(' ', StringSplitOptions.RemoveEmptyEntries), KalendarzConversions.StringList)
            .HasMaxLength(ReguliPowiadomien.MaksWyciszonych * (ReguliPowiadomien.MaksTyp + 1));
        builder.Property(x => x.Tryb).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique().HasDatabaseName("ux_powiadomienia_preferencje_uzytkownik");
    }
}

internal sealed class TerminWlasnyRepository(AppDbContext db) : ITerminWlasnyRepository
{
    public void Add(TerminWlasny termin) => db.Set<TerminWlasny>().Add(termin);

    public void Remove(TerminWlasny termin) => db.Set<TerminWlasny>().Remove(termin);

    public async Task<TerminWlasny?> GetAsync(TerminWlasnyId id, CancellationToken cancellationToken) =>
        await db.Set<TerminWlasny>().FirstOrDefaultAsync(t => t.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TerminWlasny>> ListAsync(bool tylkoAktywne, CancellationToken cancellationToken) =>
        await db.Set<TerminWlasny>().Where(t => !tylkoAktywne || (t.Aktywny && t.UkonczonoO == null)).OrderBy(t => t.Data).ThenBy(t => t.Tytul).ThenBy(t => t.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class UstawienieZrodlaRepository(AppDbContext db) : IUstawienieZrodlaRepository
{
    public void Add(UstawienieZrodlaTerminow ustawienie) => db.Set<UstawienieZrodlaTerminow>().Add(ustawienie);

    public async Task<IReadOnlyList<UstawienieZrodlaTerminow>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<UstawienieZrodlaTerminow>().ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class WykonanieTerminuRepository(AppDbContext db) : IWykonanieTerminuRepository
{
    public void Add(WykonanieTerminu wykonanie) => db.Set<WykonanieTerminu>().Add(wykonanie);

    public void Remove(WykonanieTerminu wykonanie) => db.Set<WykonanieTerminu>().Remove(wykonanie);

    public Task<WykonanieTerminu?> GetAsync(string klucz, CancellationToken cancellationToken) => db.Set<WykonanieTerminu>().FirstOrDefaultAsync(w => w.Klucz == klucz, cancellationToken);

    public async Task<IReadOnlySet<string>> KluczeAsync(CancellationToken cancellationToken) =>
        (await db.Set<WykonanieTerminu>().Select(w => w.Klucz).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
}

internal sealed class PowiadomienieRepository(AppDbContext db) : IPowiadomienieRepository
{
    public void Add(Powiadomienie powiadomienie) => db.Set<Powiadomienie>().Add(powiadomienie);

    public void Remove(Powiadomienie powiadomienie) => db.Set<Powiadomienie>().Remove(powiadomienie);

    public async Task<Powiadomienie?> GetAsync(PowiadomienieId id, Guid userId, CancellationToken cancellationToken) =>
        await db.Set<Powiadomienie>().FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Powiadomienie>> ListAsync(Guid userId, bool tylkoNieprzeczytane, DateTimeOffset? przed, int limit, CancellationToken cancellationToken) =>
        await db.Set<Powiadomienie>()
            .Where(p => p.UserId == userId && (!tylkoNieprzeczytane || p.PrzeczytanoO == null) && (przed == null || p.UtworzonoO < przed))
            .OrderByDescending(p => p.UtworzonoO).ThenByDescending(p => p.Id)
            .Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Set<Powiadomienie>().CountAsync(p => p.UserId == userId && p.PrzeczytanoO == null, cancellationToken).ConfigureAwait(false);

    public async Task<bool> ExistsAsync(Guid userId, string kluczDedup, CancellationToken cancellationToken) =>
        await db.Set<Powiadomienie>().AnyAsync(p => p.UserId == userId && p.KluczDedup == kluczDedup, cancellationToken).ConfigureAwait(false);

    public async Task<int> MarkAllReadAsync(Guid userId, DateTimeOffset teraz, CancellationToken cancellationToken) =>
        await db.Set<Powiadomienie>().Where(p => p.UserId == userId && p.PrzeczytanoO == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.PrzeczytanoO, teraz), cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Powiadomienie>> ListUnsentEmailAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        await db.Set<Powiadomienie>().Where(p => p.UserId == userId && p.WyslanoEmailO == null)
            .OrderBy(p => p.UtworzonoO).ThenBy(p => p.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> TrimReadAsync(Guid userId, int zostaw, CancellationToken cancellationToken)
    {
        var nadmiar = await db.Set<Powiadomienie>().Where(p => p.UserId == userId)
            .OrderByDescending(p => p.UtworzonoO).ThenByDescending(p => p.Id).Skip(zostaw).Where(p => p.PrzeczytanoO != null).Select(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return nadmiar.Count == 0
            ? 0
            : await db.Set<Powiadomienie>().Where(p => nadmiar.Contains(p.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class PreferencjePowiadomienRepository(AppDbContext db) : IPreferencjePowiadomienRepository
{
    public void Add(PreferencjePowiadomien preferencje) => db.Set<PreferencjePowiadomien>().Add(preferencje);

    public async Task<PreferencjePowiadomien?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Set<PreferencjePowiadomien>().FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PreferencjePowiadomien>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<PreferencjePowiadomien>().ToListAsync(cancellationToken).ConfigureAwait(false);
}
