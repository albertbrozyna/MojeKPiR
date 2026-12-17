using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Slowniki;
using MojeKpir.Domain.Slowniki;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Slowniki;

public static class SlownikiInfrastructureExtensions
{
    public static IServiceCollection AddSlownikiInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ISlownikWlasnyRepository, SlownikWlasnyRepository>();
        return services;
    }
}

/// <summary>
/// Słownik własny: jedna tabela tenantowa (RLS), pozycje jako JSONB w wierszu słownika (słownik jest mały, ładowany w całości, a pozycji się nie
/// usuwa — ADR-068). Nazwa i etykiety w zapisie <see cref="LocalizedText.ToStorage"/> (tekst albo obiekt <c>{"*":"…","en":"…"}</c>).
/// </summary>
internal sealed class SlownikWlasnyConfiguration : IEntityTypeConfiguration<SlownikWlasny>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<SlownikWlasny> builder)
    {
        builder.ToTable("slowniki_wlasne");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kod).HasMaxLength(SlownikWlasny.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Nazwa).HasConversion(v => v.ToStorage(), s => LocalizedText.Parse(s)).HasMaxLength(4000);
        builder.Property(x => x.Opis).HasMaxLength(SlownikWlasny.MaksymalnaDlugoscOpisu);
        builder.Property<List<PozycjaSlownika>>("_pozycje").HasColumnName("pozycje").HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v.Select(ZapisPozycji.Z).ToList(), Json),
                v => (JsonSerializer.Deserialize<List<ZapisPozycji>>(v, Json) ?? new List<ZapisPozycji>()).Select(p => p.DoDomeny()).ToList(),
                new ValueComparer<List<PozycjaSlownika>>(
                    (a, b) => a != null && b != null && a.SequenceEqual(b),
                    v => v.Aggregate(0, (h, p) => HashCode.Combine(h, p.Kod, p.Kolejnosc, p.Aktywna)),
                    v => v.ToList()));
        builder.Ignore(x => x.Pozycje);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Kod }).IsUnique().HasDatabaseName("ux_slowniki_wlasne_kod");
    }

    /// <summary>Kształt zapisu pozycji w JSONB (stabilny kontrakt danych, niezależny od typu domenowego).</summary>
    private sealed record ZapisPozycji(string Kod, string Etykieta, int Kolejnosc, bool Aktywna, string? Kolor, string? Wartosc)
    {
        public static ZapisPozycji Z(PozycjaSlownika p) => new(p.Kod, p.Etykieta.ToStorage(), p.Kolejnosc, p.Aktywna, p.Kolor, p.Wartosc);

        public PozycjaSlownika DoDomeny() => new(Kod, LocalizedText.Parse(Etykieta), Kolejnosc, Aktywna, Kolor, Wartosc);
    }
}

internal sealed class SlownikWlasnyRepository(AppDbContext db) : ISlownikWlasnyRepository
{
    public void Add(SlownikWlasny slownik) => db.Set<SlownikWlasny>().Add(slownik);

    public async Task<SlownikWlasny?> GetAsync(SlownikWlasnyId id, CancellationToken cancellationToken) =>
        await db.Set<SlownikWlasny>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<SlownikWlasny?> FindByKodAsync(string kod, CancellationToken cancellationToken) =>
        await db.Set<SlownikWlasny>().FirstOrDefaultAsync(s => s.Kod == kod, cancellationToken).ConfigureAwait(false);

    public Task<int> CountAsync(CancellationToken cancellationToken) => db.Set<SlownikWlasny>().CountAsync(cancellationToken);

    public async Task<IReadOnlyList<SlownikWlasny>> ListAsync(string? fraza, bool? aktywne, CancellationToken cancellationToken)
    {
        var q = db.Set<SlownikWlasny>().AsQueryable();
        if (aktywne is { } a)
        {
            q = q.Where(s => s.Aktywny == a);
        }

        var lista = await q.OrderBy(s => s.Kod).Take(SlownikiSupport.MaksymalnaLiczbaSlownikow).ToListAsync(cancellationToken).ConfigureAwait(false);

        // Liczba słowników w firmie jest ograniczona, a nazwa to zapis wielojęzyczny — fraza filtrowana w pamięci (kod i wszystkie wersje nazwy).
        return string.IsNullOrEmpty(fraza)
            ? lista
            : [.. lista.Where(s => s.Kod.Contains(fraza, StringComparison.OrdinalIgnoreCase) || s.Nazwa.Values.Values.Any(n => n.Contains(fraza, StringComparison.OrdinalIgnoreCase)))];
    }
}
