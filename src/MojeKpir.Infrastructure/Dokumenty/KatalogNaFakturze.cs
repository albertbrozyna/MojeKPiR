using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Katalog;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Dokumenty;

internal sealed class KatalogNaFakturze(AppDbContext db, ITenantContext tenant) : IKatalogNaFakturze
{
    public async Task<IReadOnlyDictionary<Guid, bool>> StanAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var szukane = ids.Select(id => new PozycjaKataloguId(id)).ToList();
        var znalezione = await db.Set<PozycjaKatalogu>().Where(p => szukane.Contains(p.Id)).Select(p => new { p.Id, p.Zarchiwizowana })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return znalezione.ToDictionary(p => p.Id.Value, p => p.Zarchiwizowana);
    }

    public async Task<IReadOnlyList<string>> KodyGtuAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var szukane = ids.Select(id => new PozycjaKataloguId(id)).ToList();
        return await db.Set<PozycjaKatalogu>().Where(p => szukane.Contains(p.Id) && p.KodGtu != null).Select(p => p.KodGtu!).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PozycjaKatalogu>> NajczestszeAsync(DateOnly od, int limit, CancellationToken cancellationToken)
    {
        var tenantId = (tenant.Current ?? throw new InvalidOperationException("Brak kontekstu tenanta.")).Value;
        var kolejnosc = await db.Database.SqlQuery<Guid>(
            $"""
            SELECT k.id AS "Value"
            FROM faktury f
            CROSS JOIN LATERAL jsonb_array_elements(f.pozycje) p
            JOIN pozycje_katalogu k ON k.id = (p ->> 'PozycjaKataloguId')::uuid AND k.tenant_id = f.tenant_id
            WHERE f.tenant_id = {tenantId} AND f.korygowana_faktura_id IS NULL AND f.data_wystawienia >= {od} AND NOT k.zarchiwizowana
            GROUP BY k.id, k.nazwa
            ORDER BY count(*) DESC, max(f.data_wystawienia) DESC, k.nazwa, k.id
            LIMIT {limit}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        var ids = kolejnosc.ConvertAll(id => new PozycjaKataloguId(id));
        var pozycje = await db.Set<PozycjaKatalogu>().Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. pozycje.OrderBy(p => kolejnosc.IndexOf(p.Id.Value))];
    }
}
