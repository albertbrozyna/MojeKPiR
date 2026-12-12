using Microsoft.Extensions.Options;
using MojeKpir.Application.Backup;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>
/// Lokalny magazyn archiwów: ścieżka powstaje wyłącznie z GUID tenanta, rodzaju (<c>backup</c>/<c>restore</c>) i GUID operacji — żadna nazwa od
/// użytkownika nie dotyka systemu plików. Zapis atomowy (plik tymczasowy + przeniesienie). Inne adaptery (S3/MinIO) to nowe klasy portu.
/// </summary>
internal sealed class LocalBackupSink : IBackupSink
{
    private static readonly HashSet<string> Kinds = new(StringComparer.Ordinal) { "backup", "restore" };
    private readonly string _root;

    public LocalBackupSink(IOptions<BackupOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _root = Path.GetFullPath(options.Value.Katalog);
    }

    public async Task<string> WriteAsync(TenantId tenant, string rodzaj, Guid id, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var path = PathFor(tenant, rodzaj, id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Path.GetRandomFileName() + ".part";
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
                await file.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }

            throw;
        }

        return $"{tenant.Value:N}/{rodzaj}/{id:N}";
    }

    public Task<Stream?> OpenReadAsync(TenantId tenant, string rodzaj, Guid id, CancellationToken cancellationToken)
    {
        var path = PathFor(tenant, rodzaj, id);
        return Task.FromResult<Stream?>(File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan) : null);
    }

    public Task DeleteAsync(TenantId tenant, string rodzaj, Guid id, CancellationToken cancellationToken)
    {
        var path = PathFor(tenant, rodzaj, id);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string PathFor(TenantId tenant, string rodzaj, Guid id)
    {
        if (!Kinds.Contains(rodzaj))
        {
            throw new ArgumentException("Nieznany rodzaj obiektu magazynu.", nameof(rodzaj));
        }

        var path = Path.GetFullPath(Path.Combine(_root, tenant.Value.ToString("N"), rodzaj, id.ToString("N") + ".mkbk"));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Ścieżka magazynu wykracza poza korzeń.");
        }

        return path;
    }
}
