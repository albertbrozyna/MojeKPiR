using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.ZdrowieKsiegi;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Rozrachunki;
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
}
