using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Faktury sprzedaży (etap 05a-2): nagłówek z migawkami stron, pozycjami i podsumowaniem w jsonb. Wystawione odtwarzane jako wystawione
/// (trigger blokuje tylko UPDATE/DELETE); odwołanie do kontrahenta przemapowywane, a gdy kontrahenta nie ma w archiwum — zostaje migawka nabywcy.
/// </summary>
internal sealed class FakturyBackup(IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "faktury";

    public int ContractVersion => 1;

    public int Order => 44;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("faktury") { ForeignKeys = ["korygowana_faktura_id", "zamowienie_id", "proforma_id"], OptionalForeignKeys = ["kontrahent_id"], OrderBy = "nr_korekty DESC, data_wystawienia, id",
            Transformer = new PozycjeKataloguTransformer(new CustomFieldsColumnTransformer(encryptor, FakturaPolaWlasne.EntityType)) },
    ];
}

/// <summary>Powiązania pozycji faktury (także stanu przed korektą) z katalogiem dostają przy restore nowe ID, jak pozostałe odwołania.</summary>
internal sealed class PozycjeKataloguTransformer(IBackupRowTransformer polaWlasne) : IBackupRowTransformer
{
    public Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken) => polaWlasne.ExportAsync(row, context, cancellationToken);

    public Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        Przemapuj(row["pozycje"], context.IdMap);
        Przemapuj((row["korekta"] as DataObject)?[nameof(DaneKorektyFaktury.PozycjePrzed)], context.IdMap);
        return polaWlasne.ImportAsync(row, context, cancellationToken);
    }

    private static void Przemapuj(DataNode? pozycje, IReadOnlyDictionary<Guid, Guid> idMap)
    {
        foreach (var pozycja in (pozycje as DataArray)?.OfType<DataObject>() ?? [])
        {
            if (pozycja[nameof(PozycjaFaktury.PozycjaKataloguId)] is DataValue v && v.TryGetValue<string>(out var stare)
                && Guid.TryParse(stare, out var id) && idMap.TryGetValue(id, out var nowe))
            {
                pozycja[nameof(PozycjaFaktury.PozycjaKataloguId)] = nowe.ToString();
            }
        }
    }
}
