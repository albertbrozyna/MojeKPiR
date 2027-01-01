using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.Kpir;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kpir;

internal sealed class FakturyZPlatnosciamiQueries(AppDbContext db) : IFakturyZPlatnosciamiQueries
{
    public async Task<IReadOnlyList<FakturaZPlatnosciami>> RokuAsync(int rok, CancellationToken cancellationToken)
    {
        var (od, @do) = (new DateOnly(rok, 1, 1), new DateOnly(rok, 12, 31));
        var faktury = await db.Set<Faktura>().AsNoTracking()
            .Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma && f.KorygowanaFakturaId == null && f.DataWystawienia >= od && f.DataWystawienia <= @do)
            .OrderBy(f => f.DataWystawienia).ThenBy(f => f.Numer)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var ids = faktury.ConvertAll(f => (Guid?)f.Id.Value);
        var rozrachunki = await db.Set<Rozrachunek>().AsNoTracking().Where(r => ids.Contains(r.DokumentId)).ToDictionaryAsync(r => r.DokumentId!.Value, cancellationToken).ConfigureAwait(false);
        var rids = rozrachunki.Values.Select(r => r.Id).ToList();
        var platnosci = await db.Set<Platnosc>().AsNoTracking().Where(p => !p.Anulowana && p.Alokacje.Any(a => rids.Contains(a.RozrachunekId)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var wgRozrachunku = platnosci.SelectMany(p => p.Alokacje.Select(a => (a.RozrachunekId, p))).ToLookup(x => x.RozrachunekId, x => x.p);
        return [.. faktury.Select(f => rozrachunki.TryGetValue(f.Id.Value, out var r) ? new FakturaZPlatnosciami(f, r, [.. wgRozrachunku[r.Id].Distinct()]) : new(f, null, []))];
    }
}
