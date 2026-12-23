namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Adresat przypomnień wskazuje konto użytkownika, które nie przechodzi do innej firmy — po restore termin trafia do wszystkich członków (adresat = null).</summary>
internal sealed class ZerujAdresataTransformer : IBackupRowTransformer
{
    public Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        row["adresat_user_id"] = null;
        return Task.CompletedTask;
    }
}

/// <summary>Klucz wykonania terminu własnego (<c>wlasny:{id}:{data}</c>) zawiera identyfikator terminu, który w odtworzonej firmie jest nowy.</summary>
internal sealed class KluczWykonaniaTransformer : IBackupRowTransformer
{
    public Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        if ((row["klucz"]?.ToString() ?? string.Empty).Split(':') is [var zrodlo, var id, var data] && zrodlo == Kalendarz.KalendarzSupport.ZrodloWlasne
            && Guid.TryParse(id, out var stary) && context.IdMap.TryGetValue(stary, out var nowy))
        {
            row["klucz"] = $"{zrodlo}:{nowy:N}:{data}";
        }

        return Task.CompletedTask;
    }
}

/// <summary>Terminy własne i ustawienia źródeł terminów firmy; skrzynki i preferencje powiadomień są osobiste (identyfikatory kont), więc nie są odtwarzane.</summary>
internal sealed class KalendarzBackup : IBackupContributor
{
    public string Module => "kalendarz";

    public int ContractVersion => 1;

    public int Order => 28;

    public IReadOnlyList<BackupTable> Tables { get; } =
    [
        new("kalendarz_terminy") { Transformer = new ZerujAdresataTransformer() },
        new("kalendarz_zrodla_ustawienia"),
        new("kalendarz_wykonane") { Transformer = new KluczWykonaniaTransformer() },
        new("powiadomienia") { Mode = BackupTableMode.Excluded, Reason = "Skrzynka powiadomień jest osobista (identyfikatory kont użytkowników) i krótkotrwała; po restore powstaje od nowa." },
        new("powiadomienia_preferencje") { Mode = BackupTableMode.Excluded, Reason = "Preferencje powiadomień są przypisane do kont użytkowników, które nie przechodzą do innej firmy." },
    ];
}
