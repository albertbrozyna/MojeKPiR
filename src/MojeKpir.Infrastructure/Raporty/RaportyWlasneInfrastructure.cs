using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Raporty;
using MojeKpir.Domain.Raporty;

namespace MojeKpir.Infrastructure.Raporty;

public static class RaportyWlasneInfrastructureExtensions
{
    public static IServiceCollection AddRaportyWlasneInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IRaportWlasnyRepository, RaportWlasnyRepository>();
        services.AddSingleton<IDefinicjaRaportuSerializer, DefinicjaRaportuSerializer>();
        return services;
    }
}

internal sealed class DefinicjaRaportuSerializer : IDefinicjaRaportuSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { MaxDepth = 8, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public string Serialize(DefinicjaRaportu definicja) => JsonSerializer.Serialize(definicja, Options);

    public DefinicjaRaportu? Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<DefinicjaRaportu>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed class RaportWlasnyConfiguration : IEntityTypeConfiguration<RaportWlasny>
{
    public void Configure(EntityTypeBuilder<RaportWlasny> builder)
    {
        builder.ToTable("raporty_wlasne");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasColumnType("text");
        builder.Property(x => x.Opis).HasColumnType("text");
        builder.Property(x => x.Definicja).HasColumnType("text");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.UzytkownikId }).HasDatabaseName("ix_raporty_wlasne_zakres");
    }
}

internal sealed class RaportWlasnyWersjaConfiguration : IEntityTypeConfiguration<RaportWlasnyWersja>
{
    public void Configure(EntityTypeBuilder<RaportWlasnyWersja> builder)
    {
        builder.ToTable("raporty_wlasne_wersje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasColumnType("text");
        builder.Property(x => x.Opis).HasColumnType("text");
        builder.Property(x => x.Definicja).HasColumnType("text");
        builder.HasIndex(x => new { x.TenantId, x.RaportId, x.Numer }).IsUnique().HasDatabaseName("ux_raporty_wlasne_wersje");
    }
}

internal sealed class RaportWlasnyRepository(Persistence.AppDbContext db) : IRaportWlasnyRepository
{
    public void Add(RaportWlasny raport, RaportWlasnyWersja wersja)
    {
        db.Set<RaportWlasny>().Add(raport);
        db.Set<RaportWlasnyWersja>().Add(wersja);
    }

    public async Task AddWersjaAsync(RaportWlasnyWersja wersja, CancellationToken cancellationToken)
    {
        db.Set<RaportWlasnyWersja>().Add(wersja);
        var najstarsza = wersja.Numer - RaportWlasny.MaksWersjiHistorii;
        db.Set<RaportWlasnyWersja>().RemoveRange(
            await db.Set<RaportWlasnyWersja>().Where(w => w.RaportId == wersja.RaportId && w.Numer <= najstarsza).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task RemoveAsync(RaportWlasny raport, CancellationToken cancellationToken)
    {
        db.Set<RaportWlasnyWersja>().RemoveRange(await db.Set<RaportWlasnyWersja>().Where(w => w.RaportId == raport.Id).ToListAsync(cancellationToken).ConfigureAwait(false));
        db.Set<RaportWlasny>().Remove(raport);
    }

    public async Task<RaportWlasny?> GetAsync(RaportWlasnyId id, CancellationToken cancellationToken) =>
        await db.Set<RaportWlasny>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RaportWlasny>> ListAsync(Guid? uzytkownikId, CancellationToken cancellationToken) =>
        await db.Set<RaportWlasny>().Where(r => r.UzytkownikId == null || r.UzytkownikId == uzytkownikId).OrderBy(r => r.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountAsync(Guid? uzytkownikId, CancellationToken cancellationToken) =>
        await db.Set<RaportWlasny>().CountAsync(r => r.UzytkownikId == uzytkownikId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RaportWlasnyWersja>> WersjeAsync(RaportWlasnyId id, CancellationToken cancellationToken) =>
        await db.Set<RaportWlasnyWersja>().Where(w => w.RaportId == id).OrderByDescending(w => w.Numer).ToListAsync(cancellationToken).ConfigureAwait(false);
}
