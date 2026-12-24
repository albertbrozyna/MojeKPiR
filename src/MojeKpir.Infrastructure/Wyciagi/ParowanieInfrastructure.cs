using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Wyciagi.Parowanie;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.Wyciagi;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Wyciagi;

internal static class ParowanieJson
{
    public static readonly JsonSerializerOptions Opcje = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static ValueComparer<T> Porownywacz<T>() => new(
        (a, b) => JsonSerializer.Serialize(a, Opcje) == JsonSerializer.Serialize(b, Opcje), v => JsonSerializer.Serialize(v, Opcje).GetHashCode(StringComparison.Ordinal),
        v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, Opcje), Opcje)!);
}

internal sealed class DopasowanieTransakcjiConfiguration : IEntityTypeConfiguration<DopasowanieTransakcji>
{
    public void Configure(EntityTypeBuilder<DopasowanieTransakcji> builder)
    {
        builder.ToTable("dopasowania_transakcji");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Cel).HasMaxLength(DopasowanieTransakcji.MaksymalnaDlugoscCelu);
        builder.Property(x => x.Okres).HasMaxLength(DopasowanieTransakcji.MaksymalnaDlugoscOkresu);
        builder.Property(x => x.Sposob).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Pewnosc).HasPrecision(5, 4);
        builder.Property<List<UzasadnienieDopasowania>>("_uzasadnienia").HasColumnName("uzasadnienia").HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, ParowanieJson.Opcje), s => JsonSerializer.Deserialize<List<UzasadnienieDopasowania>>(s, ParowanieJson.Opcje)!,
            ParowanieJson.Porownywacz<List<UzasadnienieDopasowania>>());
        builder.Ignore(x => x.Uzasadnienia);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<TransakcjaBankowa>().WithMany().HasForeignKey(x => x.TransakcjaId).OnDelete(DeleteBehavior.Cascade);

        // Jedno obowiązujące dopasowanie na transakcję i jedna transakcja na zapis — także przy równoległych żądaniach.
        builder.HasIndex(x => new { x.TenantId, x.TransakcjaId }).IsUnique().HasFilter("cofnieto_o IS NULL").HasDatabaseName("ux_dopasowania_transakcji_transakcja");
        builder.HasIndex(x => new { x.TenantId, x.ZapisId }).IsUnique().HasFilter("cofnieto_o IS NULL AND zapis_id IS NOT NULL").HasDatabaseName("ux_dopasowania_transakcji_zapis");
    }
}

internal sealed class UstawieniaParowaniaConfiguration : IEntityTypeConfiguration<UstawieniaParowania>
{
    public void Configure(EntityTypeBuilder<UstawieniaParowania> builder)
    {
        builder.ToTable("parowanie_ustawienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Dane).HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, ParowanieJson.Opcje), s => JsonSerializer.Deserialize<DaneUstawienParowania>(s, ParowanieJson.Opcje)!, ParowanieJson.Porownywacz<DaneUstawienParowania>());
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_parowanie_ustawienia_firma");
    }
}

internal sealed class ParowanieRepository(AppDbContext db) : IParowanieRepository
{
    private IQueryable<DopasowanieTransakcji> Obowiazujace => db.Set<DopasowanieTransakcji>().Where(d => d.CofnietoO == null);

    public async Task<TransakcjaBankowa?> TransakcjaAsync(TransakcjaBankowaId id, CancellationToken cancellationToken) =>
        await db.Set<TransakcjaBankowa>().FirstOrDefaultAsync(t => t.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<TransakcjaBankowa?> TransakcjaDoZmianyAsync(TransakcjaBankowaId id, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM transakcje_bankowe WHERE id = {id.Value} FOR UPDATE", cancellationToken).ConfigureAwait(false);
        return await TransakcjaAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TransakcjaBankowa>> NoweAsync(ImportWyciaguId? import, int limit, CancellationToken cancellationToken)
    {
        var q = db.Set<TransakcjaBankowa>().Where(t => t.Stan == StanTransakcji.Nowa);
        if (import is { } i)
        {
            q = q.Where(t => t.ImportId == i);
        }

        return await q.OrderBy(t => t.DataKsiegowania).ThenBy(t => t.ImportId).ThenBy(t => t.Lp).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(DopasowanieTransakcji dopasowanie) => db.Set<DopasowanieTransakcji>().Add(dopasowanie);

    public async Task<DopasowanieTransakcji?> DopasowanieAsync(TransakcjaBankowaId transakcja, CancellationToken cancellationToken) =>
        await Obowiazujace.FirstOrDefaultAsync(d => d.TransakcjaId == transakcja, cancellationToken).ConfigureAwait(false);

    public async Task<DopasowanieTransakcji?> DopasowanieZapisuAsync(Guid zapisId, CancellationToken cancellationToken) =>
        await Obowiazujace.FirstOrDefaultAsync(d => d.ZapisId == zapisId, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlySet<Guid>> PowiazaneZapisyAsync(IReadOnlyCollection<Guid> zapisy, CancellationToken cancellationToken) =>
        zapisy.Count == 0
            ? new HashSet<Guid>()
            : await Obowiazujace.Where(d => d.ZapisId != null && zapisy.Contains(d.ZapisId.Value)).Select(d => d.ZapisId!.Value).ToHashSetAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlySet<Guid>> KontrahenciRachunkuAsync(string indeksKartoteki, string? indeksTransakcji, CancellationToken cancellationToken)
    {
        var wynik = (await db.Set<RachunekKontrahenta>().Where(r => r.NumerIndeks == indeksKartoteki).Select(r => r.KontrahentId).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(k => k.Value).ToHashSet();
        if (indeksTransakcji is not null)
        {
            var zapisy = await Obowiazujace.Where(d => d.ZapisId != null && db.Set<TransakcjaBankowa>().Any(t => t.Id == d.TransakcjaId && t.KontrahentIbanIndeks == indeksTransakcji))
                .OrderByDescending(d => d.UtworzonoO).Take(100).Select(d => d.ZapisId!.Value).ToListAsync(cancellationToken).ConfigureAwait(false);
            var platnosci = zapisy.Select(z => new PlatnoscId(z)).ToList();
            wynik.UnionWith(await db.Set<Platnosc>().Where(p => platnosci.Contains(p.Id) && p.KontrahentId != null).Select(p => p.KontrahentId!.Value).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return wynik;
    }

    public async Task<IReadOnlySet<Guid>> DokumentyKsefAsync(IReadOnlyCollection<string> numery, CancellationToken cancellationToken) =>
        (await db.Set<DokumentZakupu>().Where(d => d.NumerKsef != null && numery.Contains(d.NumerKsef)).Select(d => d.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(d => d.Value).ToHashSet();

    public async Task<IReadOnlyList<Platnosc>> PlatnosciBezTransakcjiAsync(
        KierunekPlatnosci kierunek, string waluta, decimal kwota, DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var platnosci = await db.Set<Platnosc>().AsNoTracking()
            .Where(p => !p.Anulowana && p.KompensataId == null && p.Kierunek == kierunek && p.Waluta == waluta && p.Kwota == kwota && p.Data >= od && p.Data <= @do)
            .OrderBy(p => p.Data).ThenBy(p => p.Id).Take(50).ToListAsync(cancellationToken).ConfigureAwait(false);
        var zajete = await PowiazaneZapisyAsync([.. platnosci.Select(p => p.Id.Value)], cancellationToken).ConfigureAwait(false);
        return [.. platnosci.Where(p => !zajete.Contains(p.Id.Value))];
    }

    public async Task<UstawieniaParowania?> UstawieniaAsync(CancellationToken cancellationToken) =>
        await db.Set<UstawieniaParowania>().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public void Add(UstawieniaParowania ustawienia) => db.Set<UstawieniaParowania>().Add(ustawienia);
}
