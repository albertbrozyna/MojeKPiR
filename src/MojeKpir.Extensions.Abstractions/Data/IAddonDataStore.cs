using System.Text.Json;

namespace MojeKpir.Extensions.Data;

/// <summary>Rekord magazynu danych dodatku: dokument JSON (obiekt) w kolekcji dodatku, w bieżącej firmie (ADR-069).</summary>
public sealed record AddonRecord(Guid Id, string Collection, JsonElement Data, int Version, DateTimeOffset CreatedAt, DateTimeOffset ModifiedAt);

/// <summary>Strona wyników z kursorem (kolejność: od najnowszych).</summary>
public sealed record AddonRecordPage(IReadOnlyList<AddonRecord> Items, string? NextCursor);

public enum AddonWriteStatus
{
    Ok,
    NotFound,

    /// <summary>Rekord zmienił ktoś inny (oczekiwana wersja różna od bieżącej).</summary>
    Conflict,
}

/// <summary>Limity magazynu (walidatory dodatku powinny je sprawdzać, magazyn rzuca <see cref="ArgumentException"/> przy przekroczeniu).</summary>
public static class AddonDataLimits
{
    public const int MaxDataBytes = 64 * 1024;
    public const int MaxPageSize = 200;
    public const string CollectionPattern = "^[a-z0-9][a-z0-9_-]{0,63}$";
}

/// <summary>
/// Kolekcja dokumentów dodatku w bieżącej firmie — dane bez migracji bazy (kontrakt 1.1, ADR-069). Izolację tenantów zapewnia rdzeń
/// (filtr EF + RLS), zapis wchodzi do transakcji komendy (unit of work), a zmiany trafiają do dziennika audytu jak każda zmiana encji.
/// Wymaga żądania z kontekstem firmy (<c>ITenantScoped</c>); bez niego rzuca <see cref="InvalidOperationException"/>.
/// </summary>
public interface IAddonRecords
{
    Task<AddonRecordPage> ListAsync(int limit, string? cursor, CancellationToken cancellationToken);

    Task<AddonRecord?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Dodaje rekord (zapis przy zatwierdzeniu komendy). <paramref name="data"/> musi być obiektem JSON.</summary>
    AddonRecord Add(JsonElement data);

    Task<(AddonWriteStatus Status, AddonRecord? Record)> UpdateAsync(Guid id, int expectedVersion, JsonElement data, CancellationToken cancellationToken);

    Task<AddonWriteStatus> RemoveAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Magazyn danych dodatków; kolekcje są rozdzielone identyfikatorem dodatku (z manifestu) i nazwą kolekcji.</summary>
public interface IAddonDataStore
{
    IAddonRecords Collection(string addonId, string name);
}
