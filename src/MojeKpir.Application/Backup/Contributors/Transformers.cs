using MojeKpir.Application.Security;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Kolumna zaszyfrowana kluczem tenanta (AAD = tenant | cel | ID wiersza), opcjonalnie z indeksem ślepym. Eksport zapisuje wartość jawną
/// (archiwum jest szyfrowane w całości), restore szyfruje ją kluczem tenanta docelowego z nowym ID wiersza i przelicza indeks.
/// </summary>
public sealed class EncryptedColumnTransformer(
    IFieldEncryptor encryptor, IBlindIndexer indexer, string column, string purpose, string? indexColumn = null, string? indexPurpose = null)
    : IBackupRowTransformer
{
    public async Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        if (row[column] is DataValue value && value.TryGetValue<string>(out var cipher))
        {
            var id = row["id"]!.GetValue<string>();
            row[column] = await encryptor.DecryptAsync(cipher, new EncryptionContext(context.Tenant, purpose, id), cancellationToken).ConfigureAwait(false);
        }

        if (indexColumn is not null)
        {
            row.Remove(indexColumn);
        }
    }

    public async Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        if (row[column] is DataValue value && value.TryGetValue<string>(out var plain))
        {
            var id = row["id"]!.GetValue<string>();
            row[column] = await encryptor.EncryptAsync(plain, new EncryptionContext(context.Tenant, purpose, id), cancellationToken).ConfigureAwait(false);
            if (indexColumn is not null)
            {
                row[indexColumn] = await indexer.ComputeAsync(plain, indexPurpose!, context.Tenant, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// Wartości pól własnych (kolumna JSONB <c>pola_wlasne</c>): zaszyfrowane wartości (<c>{"$enc"}</c>) są jawne w archiwum jako <c>{"$plain"}</c>, a przy restore
/// szyfrowane ponownie (AAD zawiera nowe ID wiersza); referencje do innych rekordów (ID zapisane jako tekst) są przemapowywane.
/// </summary>
public sealed class CustomFieldsColumnTransformer(IFieldEncryptor encryptor, string entityType, string column = "pola_wlasne") : IBackupRowTransformer
{
    private const string Plain = "$plain";

    public async Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        if (row[column] is not DataObject values)
        {
            return;
        }

        var id = Guid.Parse(row["id"]!.GetValue<string>());
        foreach (var (key, node) in values.ToList())
        {
            if (node is DataObject map && map[CustomFieldMarkers.Encrypted] is DataValue cipher && cipher.TryGetValue<string>(out var text))
            {
                var plain = await encryptor.DecryptAsync(text, new EncryptionContext(context.Tenant, "pole-wlasne", $"{entityType}:{id}:{key}"), cancellationToken).ConfigureAwait(false);
                values[key] = new DataObject { [Plain] = plain };
            }
        }
    }

    public async Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        if (row[column] is not DataObject values)
        {
            return;
        }

        var id = Guid.Parse(row["id"]!.GetValue<string>());
        foreach (var (key, node) in values.ToList())
        {
            if (node is DataObject map && map[Plain] is DataValue plain && plain.TryGetValue<string>(out var text))
            {
                var cipher = await encryptor.EncryptAsync(text, new EncryptionContext(context.Tenant, "pole-wlasne", $"{entityType}:{id}:{key}"), cancellationToken).ConfigureAwait(false);
                values[key] = new DataObject { [CustomFieldMarkers.Encrypted] = cipher };
            }
            else
            {
                values[key] = RemapReferences(node, context.IdMap);
            }
        }
    }

    private static DataNode? RemapReferences(DataNode? node, IReadOnlyDictionary<Guid, Guid> idMap)
    {
        switch (node)
        {
            case DataValue v when v.TryGetValue<string>(out var s) && Guid.TryParse(s, out var g) && idMap.TryGetValue(g, out var mapped):
                return DataValue.Create(mapped.ToString());
            case DataObject o:
                foreach (var (k, child) in o.ToList())
                {
                    o[k] = RemapReferences(child, idMap);
                }

                return o;
            case DataArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    a[i] = RemapReferences(a[i], idMap);
                }

                return a;
            default:
                return node?.DeepClone();
        }
    }
}

internal static class CustomFieldMarkers
{
    public const string Encrypted = PolaWlasne.CustomFieldValues.EncryptedMarker;
}
