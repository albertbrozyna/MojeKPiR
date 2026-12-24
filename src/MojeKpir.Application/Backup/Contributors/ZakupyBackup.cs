using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Dokumenty zakupu i kategorie kosztów firmy (etap 05c); wbudowane kategorie pochodzą z danych reguł i nie trafiają do archiwum.</summary>
internal sealed class ZakupyBackup(IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "zakupy";

    public int ContractVersion => 1;

    public int Order => 45;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kategorie_kosztow") { OrderBy = "kod" },
        new("dokumenty_zakupu")
        {
            ForeignKeys = ["korygowany_id"], OptionalForeignKeys = ["kontrahent_id"], OrderBy = "korygowany_id DESC, data_wystawienia, id", // najpierw dokumenty pierwotne
            Transformer = new PrzypisaniaTransformer(new CustomFieldsColumnTransformer(encryptor, ZakupPolaWlasne.EntityType)),
        },
    ];
}

/// <summary>Obiekty kosztu (np. pojazdy) wskazane w pozycjach dostają przy restore nowe ID, jak pozostałe odwołania.</summary>
internal sealed class PrzypisaniaTransformer(IBackupRowTransformer polaWlasne) : IBackupRowTransformer
{
    public Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken) => polaWlasne.ExportAsync(row, context, cancellationToken);

    public Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        foreach (var pozycja in (row["pozycje"] as DataArray)?.OfType<DataObject>() ?? [])
        {
            if (pozycja[nameof(PozycjaZakupu.Przypisanie)] is DataObject przypisanie && przypisanie[nameof(PrzypisanieKosztu.ObiektId)] is DataValue v
                && v.TryGetValue<string>(out var stare) && Guid.TryParse(stare, out var id) && context.IdMap.TryGetValue(id, out var nowe))
            {
                przypisanie[nameof(PrzypisanieKosztu.ObiektId)] = nowe.ToString();
            }
        }

        return polaWlasne.ImportAsync(row, context, cancellationToken);
    }
}
