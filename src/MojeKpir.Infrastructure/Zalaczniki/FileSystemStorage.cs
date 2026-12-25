using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Infrastructure.Zalaczniki;

/// <summary>
/// Lokalny magazyn plików. Ścieżka powstaje wyłącznie z <see cref="StorageKey"/> (tenant GUID + 64 znaki hex) — nazwy od użytkownika nie
/// dotykają systemu plików; dodatkowo pełna ścieżka musi leżeć pod korzeniem magazynu. Zapis atomowy (plik tymczasowy + przeniesienie),
/// adresowanie treścią: istniejący obiekt nie jest nadpisywany.
/// </summary>
internal sealed class FileSystemStorage : IFileStorage
{
    private const string TempDirectory = "_tmp";
    private readonly string _root;

    public FileSystemStorage(IOptions<ZalacznikiOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _root = Path.GetFullPath(options.Value.Katalog);
    }

    public async Task PutAsync(StorageKey key, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var path = PathFor(key);
        if (File.Exists(path))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tempDir = Path.Combine(_root, TempDirectory);
        Directory.CreateDirectory(tempDir);
        var temp = Path.Combine(tempDir, Path.GetRandomFileName() + ".part");
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
                await file.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            try
            {
                File.Move(temp, path, overwrite: false);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Równoległy zapis tej samej treści — obiekt już jest (ta sama treść jawna; klucz pliku z istniejącej wersji).
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    public Task<Stream?> OpenReadAsync(StorageKey key, CancellationToken cancellationToken)
    {
        var path = PathFor(key);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan)
            : null;
        return Task.FromResult(stream);
    }

    public Task<bool> ExistsAsync(StorageKey key, CancellationToken cancellationToken) => Task.FromResult(File.Exists(PathFor(key)));

    public Task DeleteAsync(StorageKey key, CancellationToken cancellationToken)
    {
        var path = PathFor(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TenantId>> ListTenantsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TenantId>>(!Directory.Exists(_root)
            ? []
            : [.. Directory.EnumerateDirectories(_root).Select(Path.GetFileName)
                .Select(n => Guid.TryParseExact(n, "N", out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).Select(id => new TenantId(id))]);

    public async IAsyncEnumerable<ObiektMagazynu> ListAsync(TenantId tenant, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var katalog = new DirectoryInfo(Path.Combine(_root, tenant.Value.ToString("N")));
        if (!katalog.Exists)
        {
            yield break;
        }

        foreach (var plik in katalog.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (StorageKey.Poprawna(plik.Name) && plik.FullName == PathFor(new StorageKey(tenant, plik.Name)))
            {
                yield return new ObiektMagazynu(new StorageKey(tenant, plik.Name), plik.Length, plik.LastWriteTimeUtc);
            }
        }
    }

    public Task<int> CleanTemporaryAsync(DateTimeOffset starszeNiz, bool usun, CancellationToken cancellationToken)
    {
        var katalog = new DirectoryInfo(Path.Combine(_root, TempDirectory));
        var stare = katalog.Exists ? katalog.EnumerateFiles("*.part").Where(p => p.LastWriteTimeUtc < starszeNiz.UtcDateTime).ToList() : [];
        if (usun)
        {
            stare.ForEach(p => p.Delete());
        }

        return Task.FromResult(stare.Count);
    }

    internal string PathFor(StorageKey key)
    {
        if (key.Tenant.Value == Guid.Empty || !StorageKey.Poprawna(key.Name))
        {
            throw new ArgumentException("Niepoprawny klucz obiektu.", nameof(key));
        }

        var path = Path.GetFullPath(Path.Combine(_root, key.Tenant.Value.ToString("N"), key.Name[..2], key.Name));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Ścieżka obiektu wychodzi poza korzeń magazynu.");
        }

        return path;
    }
}
