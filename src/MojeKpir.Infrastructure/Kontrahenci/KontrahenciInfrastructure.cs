using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Adresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Infrastructure.Kontrahenci;

public static class KontrahenciInfrastructureExtensions
{
    public static IServiceCollection AddKontrahenciInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IKontrahentRepository, KontrahentRepository>();
        services.AddScoped<IRachunekKontrahentaRepository, RachunekKontrahentaRepository>();
        services.AddSingleton<IReencryptable, RachunkiKontrahentowReencryptor>();
        return services;
    }
}

internal sealed class KontrahentConfiguration : IEntityTypeConfiguration<Kontrahent>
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

    public void Configure(EntityTypeBuilder<Kontrahent> builder)
    {
        builder.ToTable("kontrahenci");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(48);
        builder.Property(x => x.RodzajIdentyfikatora).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Identyfikator).HasMaxLength(40);
        builder.Property(x => x.KrajIdentyfikatora).HasMaxLength(2);
        builder.Property(x => x.Nazwa).HasMaxLength(Kontrahent.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Adres).HasConversion(AdresConverter).HasColumnType("jsonb");
        builder.Property(x => x.Kraj).HasMaxLength(2);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.Telefon).HasMaxLength(32);
        builder.Property(x => x.Notatki).HasMaxLength(2000);
        builder.Ignore(x => x.Nip);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Nazwa, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.UtworzonoO, x.Id });

        // Unikalność aktywnego NIP w tenancie (ten sam NIP w innym tenancie jest dozwolony).
        builder.HasIndex(x => new { x.TenantId, x.Identyfikator }).IsUnique()
            .HasFilter("rodzaj_identyfikatora = 'Nip' AND NOT zarchiwizowany")
            .HasDatabaseName("ux_kontrahenci_aktywny_nip");
    }
}

internal sealed class RachunekKontrahentaConfiguration : IEntityTypeConfiguration<RachunekKontrahenta>
{
    public void Configure(EntityTypeBuilder<RachunekKontrahenta> builder)
    {
        builder.ToTable("kontrahent_rachunki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.NumerZaszyfrowany).HasMaxLength(512);
        builder.Property(x => x.NumerIndeks).HasMaxLength(128);
        builder.Property(x => x.NumerMaskowany).HasMaxLength(40);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.StatusWeryfikacji).HasMaxLength(32);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.KontrahentId, x.NumerIndeks }).IsUnique();
    }
}

internal sealed class KontrahentRepository(AppDbContext db) : IKontrahentRepository
{
    public void Add(Kontrahent kontrahent) => db.Set<Kontrahent>().Add(kontrahent);

    public async Task<Kontrahent?> GetAsync(KontrahentId id, CancellationToken cancellationToken) =>
        // Kontrahenta założonego w tej samej operacji (np. import faktury z KSeF) nie ma jeszcze w bazie.
        await db.Set<Kontrahent>().FirstOrDefaultAsync(k => k.Id == id, cancellationToken).ConfigureAwait(false) ?? db.Set<Kontrahent>().Local.FirstOrDefault(k => k.Id == id);

    public async Task<Kontrahent?> FindActiveByNipAsync(string nip, KontrahentId? except, CancellationToken cancellationToken) =>
        await db.Set<Kontrahent>()
            .Where(k => k.RodzajIdentyfikatora == RodzajIdentyfikatora.Nip && k.Identyfikator == nip && !k.Zarchiwizowany && (except == null || k.Id != except))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Kontrahent>> SearchAsync(KryteriaKontrahentow c, CancellationToken cancellationToken)
    {
        var q = db.Set<Kontrahent>().WithCustomFieldFilters(db, c.PolaWlasne).Where(k => k.Zarchiwizowany == c.Zarchiwizowani);
        if (c.Dostawca == true)
        {
            q = q.Where(k => k.Dostawca);
        }

        if (c.Odbiorca == true)
        {
            q = q.Where(k => k.Odbiorca);
        }

        if (c.Kraj is not null)
        {
            q = q.Where(k => k.Kraj == c.Kraj);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = "%" + Escape(c.Fraza) + "%";
            var cyfry = new string([.. c.Fraza.Where(char.IsAsciiDigit)]);
            q = cyfry.Length >= 2 && cyfry.Length == c.Fraza.Replace("-", string.Empty, StringComparison.Ordinal).Length
                ? q.Where(k => EF.Functions.ILike(k.Nazwa, wzorzec) || (k.Identyfikator != null && k.Identyfikator.Contains(cyfry)))
                : q.Where(k => EF.Functions.ILike(k.Nazwa, wzorzec));
        }

        var uporzadkowane = c.PolaSort is { } sortPola
            ? q.OrderByCustomField(sortPola, c.Malejaco).ThenBy(k => k.Id)
            : (c.Sortowanie, c.Malejaco) switch
        {
            ("nazwa", false) => q.OrderBy(k => k.Nazwa).ThenBy(k => k.Id),
            ("nazwa", true) => q.OrderByDescending(k => k.Nazwa).ThenByDescending(k => k.Id),
            (_, false) => q.OrderBy(k => k.UtworzonoO).ThenBy(k => k.Id),
            _ => q.OrderByDescending(k => k.UtworzonoO).ThenByDescending(k => k.Id),
        };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}

internal sealed class RachunekKontrahentaRepository(AppDbContext db) : IRachunekKontrahentaRepository
{
    public void Add(RachunekKontrahenta rachunek) => db.Set<RachunekKontrahenta>().Add(rachunek);

    public void Remove(RachunekKontrahenta rachunek) => db.Set<RachunekKontrahenta>().Remove(rachunek);

    public async Task<IReadOnlyList<RachunekKontrahenta>> ListAsync(KontrahentId kontrahentId, CancellationToken cancellationToken) =>
        await db.Set<RachunekKontrahenta>().Where(r => r.KontrahentId == kontrahentId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Re-szyfrowanie numerów rachunków kontrahentów po rotacji DEK tenanta.</summary>
internal sealed class RachunkiKontrahentowReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "kontrahent-rachunek";

    public IReadOnlyCollection<string> Kolumny => ["kontrahent_rachunki.numer_zaszyfrowany"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var r in await db.Set<RachunekKontrahenta>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(r.NumerZaszyfrowany, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, "kontrahent-rachunek", r.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(r.NumerZaszyfrowany, context, cancellationToken).ConfigureAwait(false);
            r.PodmienSzyfrogram(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
