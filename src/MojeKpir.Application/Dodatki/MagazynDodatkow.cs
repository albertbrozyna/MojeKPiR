using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dodatki;
using MojeKpir.Extensions.Data;

namespace MojeKpir.Application.Dodatki;

/// <summary>Port repozytorium rekordów dodatków (implementacja EF w Infrastructure; filtr tenanta + RLS).</summary>
public interface IRekordDodatkuRepository
{
    void Add(RekordDodatku rekord);

    void Remove(RekordDodatku rekord);

    Task<RekordDodatku?> GetAsync(string dodatek, string kolekcja, RekordDodatkuId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RekordDodatku>> ListAsync(string dodatek, string kolekcja, int pomin, int ile, CancellationToken cancellationToken);
}

/// <summary>Magazyn danych dodatków (ADR-069): kolekcje dokumentów JSON w bieżącej firmie, zapis w transakcji komendy.</summary>
internal sealed partial class MagazynDodatkow(IRekordDodatkuRepository repo, ITenantContext tenant, IIdGenerator ids, TimeProvider time) : IAddonDataStore
{
    private IRekordDodatkuRepository Repo => repo;

    private ITenantContext TenantContext => tenant;

    private IIdGenerator Ids => ids;

    private TimeProvider Time => time;

    public IAddonRecords Collection(string addonId, string name)
    {
        if (string.IsNullOrWhiteSpace(addonId) || addonId.Length > RekordDodatku.MaksDodatek || !DodatekRegex().IsMatch(addonId))
        {
            throw new ArgumentException("Identyfikator dodatku jak w manifeście (^[a-z0-9][a-z0-9._-]{0,63}$).", nameof(addonId));
        }

        if (string.IsNullOrWhiteSpace(name) || !KolekcjaRegex().IsMatch(name))
        {
            throw new ArgumentException($"Nazwa kolekcji musi pasować do {AddonDataLimits.CollectionPattern}.", nameof(name));
        }

        return new Kolekcja(this, addonId, name);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$")]
    private static partial Regex DodatekRegex();

    [GeneratedRegex(AddonDataLimits.CollectionPattern)]
    private static partial Regex KolekcjaRegex();

    private sealed class Kolekcja(MagazynDodatkow m, string dodatek, string nazwa) : IAddonRecords
    {
        public async Task<AddonRecordPage> ListAsync(int limit, string? cursor, CancellationToken cancellationToken)
        {
            Tenant();
            var ile = Math.Clamp(limit, 1, AddonDataLimits.MaxPageSize);
            var pomin = int.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p > 0 ? p : 0;
            var wiersze = await m.Repo.ListAsync(dodatek, nazwa, pomin, ile + 1, cancellationToken).ConfigureAwait(false);
            var nastepny = wiersze.Count > ile ? (pomin + ile).ToString(CultureInfo.InvariantCulture) : null;
            return new AddonRecordPage([.. wiersze.Take(ile).Select(Dto)], nastepny);
        }

        public async Task<AddonRecord?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            Tenant();
            var r = await m.Repo.GetAsync(dodatek, nazwa, new RekordDodatkuId(id), cancellationToken).ConfigureAwait(false);
            return r is null ? null : Dto(r);
        }

        public AddonRecord Add(JsonElement data)
        {
            var r = RekordDodatku.Utworz(new RekordDodatkuId(m.Ids.NewId()), Tenant(), dodatek, nazwa, Serializuj(data), m.Time.GetUtcNow());
            m.Repo.Add(r);
            return Dto(r);
        }

        public async Task<(AddonWriteStatus Status, AddonRecord? Record)> UpdateAsync(Guid id, int expectedVersion, JsonElement data, CancellationToken cancellationToken)
        {
            Tenant();
            var tresc = Serializuj(data);
            var r = await m.Repo.GetAsync(dodatek, nazwa, new RekordDodatkuId(id), cancellationToken).ConfigureAwait(false);
            if (r is null)
            {
                return (AddonWriteStatus.NotFound, null);
            }

            return r.Zmien(expectedVersion, tresc, m.Time.GetUtcNow()) ? (AddonWriteStatus.Ok, Dto(r)) : (AddonWriteStatus.Conflict, Dto(r));
        }

        public async Task<AddonWriteStatus> RemoveAsync(Guid id, CancellationToken cancellationToken)
        {
            Tenant();
            var r = await m.Repo.GetAsync(dodatek, nazwa, new RekordDodatkuId(id), cancellationToken).ConfigureAwait(false);
            if (r is null)
            {
                return AddonWriteStatus.NotFound;
            }

            m.Repo.Remove(r);
            return AddonWriteStatus.Ok;
        }

        private Domain.SharedKernel.Primitives.TenantId Tenant() =>
            m.TenantContext.Current ?? throw new InvalidOperationException("Magazyn dodatków wymaga kontekstu firmy (żądanie ITenantScoped).");

        private static string Serializuj(JsonElement data)
        {
            if (data.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Dane rekordu dodatku muszą być obiektem JSON.", nameof(data));
            }

            var json = data.GetRawText();
            return Encoding.UTF8.GetByteCount(json) > AddonDataLimits.MaxDataBytes
                ? throw new ArgumentException($"Dane rekordu dodatku przekraczają {AddonDataLimits.MaxDataBytes / 1024} KB.", nameof(data))
                : json;
        }

        private static AddonRecord Dto(RekordDodatku r)
        {
            using var doc = JsonDocument.Parse(r.Dane);
            return new AddonRecord(r.Id.Value, r.Kolekcja, doc.RootElement.Clone(), r.Wersja, r.UtworzonoO, r.ZmienionoO);
        }
    }
}
