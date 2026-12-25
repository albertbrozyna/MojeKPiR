using MojeKpir.Domain.Cykliczne;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>
/// Harmonogramy faktur cyklicznych z historią. Po odtworzeniu nic nie wystawia się samo: aktywne harmonogramy są wstrzymane, a zgoda na automat znika —
/// firma źródłowa może nadal działać i powstałyby podwójne faktury.
/// </summary>
internal sealed class CykliczneBackup : IBackupContributor
{
    public string Module => "faktury_cykliczne";

    public int ContractVersion => 1;

    public int Order => 63;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("faktury_cykliczne") { ForeignKeys = ["kontrahent_id"], UserColumns = ["utworzyl_id"], OrderBy = "utworzono_o, id", Transformer = new HarmonogramTransformer() },
        new("faktury_cykliczne_wystawienia")
        {
            ForeignKeys = ["harmonogram_id"], OptionalForeignKeys = ["faktura_id"], UserColumns = ["uzytkownik_id"], OrderBy = "utworzono_o, id",
        },
    ];

    private sealed class HarmonogramTransformer : IBackupRowTransformer
    {
        public Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
        {
            foreach (var pozycja in ((row["tresc"] as DataObject)?["pozycje"] as DataArray)?.OfType<DataObject>() ?? [])
            {
                if (pozycja["pozycjaKataloguId"] is DataValue v && v.TryGetValue<string>(out var stare) && Guid.TryParse(stare, out var id) && context.IdMap.TryGetValue(id, out var nowe))
                {
                    pozycja["pozycjaKataloguId"] = nowe.ToString();
                }
            }

            row["potwierdzenie"] = null;
            if (row["status"] is DataValue status && status.TryGetValue<string>(out var s) && s == nameof(StatusHarmonogramu.Aktywny))
            {
                row["status"] = nameof(StatusHarmonogramu.Wstrzymany);
            }

            return Task.CompletedTask;
        }
    }
}
