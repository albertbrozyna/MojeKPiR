using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.ZdrowieKsiegi;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.ZdrowieKsiegi;

public static class ZdrowieKsiegiInfrastructureExtensions
{
    public static IServiceCollection AddZdrowieKsiegiInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IZdrowieKsiegiOdczyt, ZdrowieKsiegiOdczyt>();
        return services;
    }
}

internal sealed class ZdrowieKsiegiOdczyt(AppDbContext db) : IZdrowieKsiegiOdczyt
{
    public async Task<IReadOnlyList<string>> NumeryAsync(
        IReadOnlyCollection<string> typyDokumentow, IReadOnlyCollection<string> rodzajePism, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        var faktury = await db.Set<Faktura>().Where(f => typyDokumentow.Contains(f.TypDokumentu) && f.Numer != null && f.DataWystawienia >= od && f.DataWystawienia <= doDnia)
            .Select(f => f.Numer!).ToListAsync(cancellationToken).ConfigureAwait(false);
        var zakupy = await db.Set<DokumentZakupu>()
            .Where(d => typyDokumentow.Contains(d.TypDokumentu) && d.Status != StatusDokumentuZakupu.Szkic && d.DataWystawienia >= od && d.DataWystawienia <= doDnia)
            .Select(d => d.NumerObcy).ToListAsync(cancellationToken).ConfigureAwait(false);
        var pisma = rodzajePism.Count == 0
            ? []
            : await db.Set<PismoWindykacyjne>().Where(p => rodzajePism.Contains(p.Rodzaj) && p.DataWystawienia >= od && p.DataWystawienia <= doDnia)
                .Select(p => p.Numer).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. faktury, .. zakupy, .. pisma];
    }

    public async Task<IReadOnlyList<Guid>> BezKsiegowaniaAsync(DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        var faktury = await db.Set<Faktura>()
            .Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma && f.DataWystawienia >= od && f.DataWystawienia <= doDnia)
            .Select(f => new { f.Id, f.DataWystawienia }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var zakupy = await db.Set<DokumentZakupu>()
            .Where(d => d.Status == StatusDokumentuZakupu.Zatwierdzony && d.DataWystawienia >= od && d.DataWystawienia <= doDnia)
            .Select(d => new { d.Id, d.DataWystawienia }).ToListAsync(cancellationToken).ConfigureAwait(false);

        // Jak w ewidencji VAT: porównanie identyfikatora z konwersją i Guid nie tłumaczy się w podzapytaniu, więc różnica zbiorów powstaje w pamięci.
        List<(Guid Id, DateOnly Data)> dokumenty = [.. faktury.Select(f => (f.Id.Value, f.DataWystawienia)), .. zakupy.Select(d => (d.Id.Value, d.DataWystawienia))];
        var id = dokumenty.Select(d => d.Id).ToList();
        var rozpatrzone = await db.Set<AutoksiegowanieDokumentu>().Where(a => id.Contains(a.DokumentId)).Select(a => a.DokumentId)
            .ToHashSetAsync(cancellationToken).ConfigureAwait(false);
        return [.. dokumenty.Where(d => !rozpatrzone.Contains(d.Id)).OrderBy(d => d.Data).ThenBy(d => d.Id).Select(d => d.Id)];
    }

    public async Task<IReadOnlyList<KsiegowanieZDokumentu>> KsiegowaniaKpirAsync(DateOnly od, DateOnly doDnia, int limit, CancellationToken cancellationToken)
    {
        var rekordy = await db.Set<AutoksiegowanieDokumentu>().AsNoTracking().Where(a => a.WpisId != null && a.DataZdarzenia >= od && a.DataZdarzenia <= doDnia)
            .OrderBy(a => a.DataZdarzenia).ThenBy(a => a.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        var id = rekordy.Select(a => new WpisKpirId(a.WpisId!.Value)).ToList();
        var surowe = id.ConvertAll(i => i.Value);
        var wpisy = await db.Set<WpisKpir>().AsNoTracking().Where(w => id.Contains(w.Id)).ToDictionaryAsync(w => w.Id.Value, cancellationToken).ConfigureAwait(false);
        var storna = await db.Set<WpisKpir>().Where(w => w.PowiazanyWpisId != null && surowe.Contains(w.PowiazanyWpisId.Value)).Select(w => w.PowiazanyWpisId!.Value)
            .ToHashSetAsync(cancellationToken).ConfigureAwait(false);

        // Zapis, którego nie ma w księdze, mógł trafić do ewidencji przychodów — to nie jest usunięcie.
        var ewidencja = id.Where(i => !wpisy.ContainsKey(i.Value)).Select(i => new WpisEwidencjiId(i.Value)).ToList();
        var wEwidencji = ewidencja.Count == 0
            ? []
            : (await db.Set<WpisEwidencji>().Where(w => ewidencja.Contains(w.Id)).Select(w => w.Id).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(i => i.Value).ToHashSet();
        return
        [
            .. rekordy.Where(a => !wEwidencji.Contains(a.WpisId!.Value))
                .Select(a => new KsiegowanieZDokumentu(a.DokumentId, a.Regula, a.DataZdarzenia!.Value, wpisy.GetValueOrDefault(a.WpisId!.Value), storna.Contains(a.WpisId!.Value))),
        ];
    }

    public async Task<IReadOnlyList<WpisKpir>> ReczneWpisyKpirAsync(DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        var wpisy = await db.Set<WpisKpir>().AsNoTracking()
            .Where(w => w.DokumentZrodlowyId == null && w.Rodzaj == RodzajWpisuKpir.Zwykly && w.DataZdarzenia >= od && w.DataZdarzenia <= doDnia).ToListAsync(cancellationToken).ConfigureAwait(false);
        var storna = await db.Set<WpisKpir>().Where(w => w.PowiazanyWpisId != null).Select(w => w.PowiazanyWpisId!.Value).ToHashSetAsync(cancellationToken).ConfigureAwait(false);
        return [.. wpisy.Where(w => !storna.Contains(w.Id.Value))];
    }

    public async Task<IReadOnlyList<KsiegowanieWEwidencji>> KsiegowaniaEwidencjiAsync(DateOnly od, DateOnly doDnia, int limit, CancellationToken cancellationToken)
    {
        var rekordy = await db.Set<AutoksiegowanieDokumentu>().AsNoTracking().Where(a => a.WpisId != null && a.DataZdarzenia >= od && a.DataZdarzenia <= doDnia)
            .OrderBy(a => a.DataZdarzenia).ThenBy(a => a.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        var surowe = rekordy.ConvertAll(a => a.WpisId!.Value);
        var id = surowe.ConvertAll(i => new WpisEwidencjiId(i));
        var wpisy = await db.Set<WpisEwidencji>().AsNoTracking().Where(w => id.Contains(w.Id)).ToDictionaryAsync(w => w.Id.Value, cancellationToken).ConfigureAwait(false);
        var storna = await db.Set<WpisEwidencji>().Where(w => w.PowiazanyWpisId != null && surowe.Contains(w.PowiazanyWpisId.Value)).Select(w => w.PowiazanyWpisId!.Value)
            .ToHashSetAsync(cancellationToken).ConfigureAwait(false);

        var ksiega = surowe.Where(i => !wpisy.ContainsKey(i)).Select(i => new WpisKpirId(i)).ToList();
        var wKsiedze = ksiega.Count == 0
            ? []
            : (await db.Set<WpisKpir>().Where(w => ksiega.Contains(w.Id)).Select(w => w.Id).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(i => i.Value).ToHashSet();
        return
        [
            .. rekordy.Where(a => !wKsiedze.Contains(a.WpisId!.Value))
                .Select(a => new KsiegowanieWEwidencji(a.DokumentId, a.Regula, a.DataZdarzenia!.Value, wpisy.GetValueOrDefault(a.WpisId!.Value), storna.Contains(a.WpisId!.Value))),
        ];
    }

    public async Task<IReadOnlyList<WpisEwidencji>> ReczneWpisyEwidencjiAsync(DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        var wpisy = await db.Set<WpisEwidencji>().AsNoTracking()
            .Where(w => w.DokumentZrodlowyId == null && w.Rodzaj == RodzajWpisuEwidencji.Zwykly && w.DataPrzychodu >= od && w.DataPrzychodu <= doDnia)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var storna = await db.Set<WpisEwidencji>().Where(w => w.PowiazanyWpisId != null).Select(w => w.PowiazanyWpisId!.Value).ToHashSetAsync(cancellationToken).ConfigureAwait(false);
        return [.. wpisy.Where(w => !storna.Contains(w.Id.Value))];
    }
}
