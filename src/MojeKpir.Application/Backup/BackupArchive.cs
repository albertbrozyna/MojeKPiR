using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Backup;

public sealed record ManifestPlik(string Sciezka, long Rozmiar, string Sha256);

public sealed record ManifestTabela(string Tabela, string Tryb, long Wiersze, string? Plik);

public sealed record ManifestModul(string Nazwa, int WersjaKontraktu, IReadOnlyList<ManifestTabela> Tabele);

public sealed record ManifestAudytu(long Wpisy, long OstatniSeq, string OstatniHash, bool Zweryfikowany, string? Plik);

/// <summary>Manifest archiwum (<c>manifest.json</c>): wersja formatu i schematu, tenant źródłowy, lista plików z SHA-256, wersje kontraktów modułów.</summary>
public sealed record BackupManifest(
    int WersjaFormatu, string? WersjaSchematu, Guid KopiaId, Guid ZrodloTenantId, string ZrodloTenantNazwa, DateTimeOffset UtworzonoO,
    IReadOnlyList<ManifestModul> Moduly, ManifestAudytu Audyt, IReadOnlyList<ManifestPlik> Pliki);

internal static partial class BackupFormat
{
    public const int Version = 1;
    public const string ManifestPath = "manifest.json";
    public const string SignaturePath = "manifest.sig";
    public const string AuditPath = "audit/audit_entries.ndjson";

    /// <summary>Dozwolone nazwy wpisów ZIP (biała lista: odrzuca zip slip, ścieżki absolutne, katalogi i nieznane pliki).</summary>
    [GeneratedRegex("^(manifest\\.json|manifest\\.sig|audit/audit_entries\\.ndjson|data/[a-z0-9_]{1,64}/[a-z0-9_]{1,64}\\.ndjson|files/[0-9a-f]{64})$", RegexOptions.CultureInvariant)]
    public static partial Regex EntryName();

    public static string DataPath(string module, string table) => $"data/{module}/{table}.ndjson";

    public static string FilePath(string name) => $"files/{name}";

    public static byte[] ManifestKey(byte[] archiveKey) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, archiveKey, 32, salt: null, info: "mojekpir-backup-manifest-v1"u8.ToArray());

    public static string Sign(byte[] archiveKey, byte[] manifestBytes) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(ManifestKey(archiveKey), manifestBytes));
}

/// <summary>Budowa archiwum ZIP w pamięci (z limitem), z SHA-256 każdego pliku i podpisem HMAC manifestu.</summary>
internal sealed class ArchiveWriter : IBackupFiles, IDisposable
{
    private readonly IBackupJson _json;
    private readonly MemoryStream _buffer = new();
    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ManifestPlik> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _pendingFiles = new(StringComparer.Ordinal);
    private readonly long _maxBytes;
    private long _total;
    private bool _finished;

    public ArchiveWriter(long maxBytes, IBackupJson json)
    {
        _maxBytes = maxBytes;
        _json = json;
        _zip = new ZipArchive(_buffer, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8);
    }

    public IReadOnlyCollection<ManifestPlik> Entries => _entries.Values;

    public bool Contains(string name) => _pendingFiles.ContainsKey(name) || _entries.ContainsKey(BackupFormat.FilePath(name));

    /// <summary>Pliki (załączniki) są buforowane w pamięci i zapisywane do ZIP po zamknięciu bieżącego wpisu — ZIP w trybie tworzenia pozwala na jeden otwarty wpis naraz.</summary>
    public async Task AddAsync(string name, Stream content, CancellationToken cancellationToken)
    {
        if (Contains(name))
        {
            return;
        }

        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
        AddBudget(copy.Length);
        _pendingFiles[name] = copy.ToArray();
    }

    public async Task FlushFilesAsync(CancellationToken cancellationToken)
    {
        foreach (var (name, bytes) in _pendingFiles.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var path = BackupFormat.FilePath(name);
            await WriteEntryAsync(path, async s => await s.WriteAsync(bytes, cancellationToken).ConfigureAwait(false), cancellationToken, countBudget: false).ConfigureAwait(false);
        }

        _pendingFiles.Clear();
    }

    public Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);

    public async Task<long> AddNdjsonAsync(string path, IAsyncEnumerable<DataObject> rows, CancellationToken cancellationToken)
    {
        long count = 0;
        await WriteEntryAsync(path, async s =>
        {
            await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                var line = Encoding.UTF8.GetBytes(_json.Serialize(row) + "\n");
                await s.WriteAsync(line, cancellationToken).ConfigureAwait(false);
                count++;
            }
        }, cancellationToken).ConfigureAwait(false);
        return count;
    }

    public async Task<byte[]> AddManifestAsync(BackupManifest manifest, byte[] archiveKey, CancellationToken cancellationToken)
    {
        var bytes = _json.SerializeManifest(manifest);
        await WriteRawAsync(BackupFormat.ManifestPath, bytes, cancellationToken).ConfigureAwait(false);
        await WriteRawAsync(BackupFormat.SignaturePath, Encoding.ASCII.GetBytes(BackupFormat.Sign(archiveKey, bytes)), cancellationToken).ConfigureAwait(false);
        return bytes;
    }

    /// <summary>Kończy ZIP i zwraca strumień do odczytu od początku.</summary>
    public MemoryStream Finish()
    {
        _zip.Dispose();
        _buffer.Position = 0;
        _finished = true;
        return _buffer;
    }

    public void Dispose()
    {
        _zip.Dispose();
        if (!_finished)
        {
            _buffer.Dispose();
        }
    }

    private async Task WriteRawAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        AddBudget(bytes.Length);
        var entry = _zip.CreateEntry(path, CompressionLevel.Optimal);
        var stream = entry.Open();
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WriteEntryAsync(string path, Func<Stream, Task> write, CancellationToken cancellationToken, bool countBudget = true)
    {
        var entry = _zip.CreateEntry(path, CompressionLevel.Optimal);
        var stream = entry.Open();
        await using (stream.ConfigureAwait(false))
        {
            using var counting = new HashingCountingStream(stream);
            await write(counting).ConfigureAwait(false);
            if (countBudget)
            {
                AddBudget(counting.Length);
            }

            _entries[path] = new ManifestPlik(path, counting.Length, counting.Hash());
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private void AddBudget(long bytes)
    {
        _total += bytes;
        if (_total > _maxBytes)
        {
            throw new BackupLimitException("Archiwum przekracza dozwolony rozmiar po rozpakowaniu.");
        }
    }
}

public sealed class BackupLimitException(string message) : Exception(message);

internal sealed class HashingCountingStream(Stream inner) : Stream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => Written;

    public override long Position
    {
        get => Length;
        set => throw new NotSupportedException();
    }

    public string Hash() => Convert.ToHexStringLower(_hash.GetHashAndReset());

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        inner.Write(buffer);
        _hash.AppendData(buffer);
        Written += buffer.Length;
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        _hash.AppendData(buffer.Span);
        Written += buffer.Length;
    }

    public long Written { get; private set; }

    public override void Flush() => inner.Flush();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hash.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Odczyt i walidacja archiwum: biała lista nazw, limity (liczba wpisów, rozmiar po rozpakowaniu), podpis i SHA-256 każdego pliku.</summary>
internal sealed class ArchiveReader : IBackupFiles, IDisposable
{
    private readonly IBackupJson _json;
    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _entries = new(StringComparer.Ordinal);

    private ArchiveReader(ZipArchive zip, IBackupJson json)
    {
        _zip = zip;
        _json = json;
    }

    public BackupManifest Manifest { get; private set; } = null!;

    public byte[] ManifestBytes { get; private set; } = [];

    public static Result<ArchiveReader> Open(Stream zip, byte[] archiveKey, BackupOptions options, IBackupJson json)
    {
        ArchiveReader? reader = null;
        try
        {
            reader = new ArchiveReader(new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true, Encoding.UTF8), json);
            var wynik = reader.Validate(archiveKey, options);
            if (wynik.IsFailure)
            {
                reader.Dispose();
                return wynik.Error;
            }

            return reader;
        }
        catch (Exception ex) when (ex is InvalidDataException or BackupFormatException or IOException or NotSupportedException)
        {
            reader?.Dispose();
            return BackupErrors.Uszkodzone;
        }
    }

    public bool Contains(string name) => _entries.ContainsKey(BackupFormat.FilePath(name));

    public Task AddAsync(string name, Stream content, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult(_entries.TryGetValue(BackupFormat.FilePath(name), out var entry) ? OpenEntry(entry) : null);

    public Stream? OpenPath(string path) => _entries.TryGetValue(path, out var entry) ? OpenEntry(entry) : null;

    public async IAsyncEnumerable<DataObject> ReadNdjsonAsync(string path, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!_entries.TryGetValue(path, out var entry))
        {
            yield break;
        }

        var stream = entry.Open();
        await using (stream.ConfigureAwait(false))
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false)) is not null)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                if (_json.Parse(line) is not DataObject row)
                {
                    throw new InvalidDataException("Wiersz archiwum nie jest obiektem JSON.");
                }

                yield return row;
            }
        }
    }

    public void Dispose() => _zip.Dispose();

    private static Stream OpenEntry(ZipArchiveEntry entry) => entry.Open();

    private Result<bool> Validate(byte[] archiveKey, BackupOptions options)
    {
        if (_zip.Entries.Count > options.MaksWpisowWArchiwum)
        {
            return BackupErrors.ZaDuzoWpisow;
        }

        long declared = 0;
        foreach (var entry in _zip.Entries)
        {
            if (!BackupFormat.EntryName().IsMatch(entry.FullName) || !_entries.TryAdd(entry.FullName, entry))
            {
                return BackupErrors.Uszkodzone;
            }

            declared += entry.Length;
            if (declared > options.MaksRozmiarPoRozpakowaniuBajtow)
            {
                return BackupErrors.ZaDuzoPoRozpakowaniu;
            }
        }

        if (!_entries.TryGetValue(BackupFormat.ManifestPath, out var manifestEntry) || !_entries.TryGetValue(BackupFormat.SignaturePath, out var sigEntry) || sigEntry.Length > 128)
        {
            return BackupErrors.Uszkodzone;
        }

        ManifestBytes = ReadBounded(manifestEntry, 16 * 1024 * 1024);
        var signature = Encoding.ASCII.GetString(ReadBounded(sigEntry, 128));
        var expected = BackupFormat.Sign(archiveKey, ManifestBytes);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(signature), Encoding.ASCII.GetBytes(expected)))
        {
            return BackupErrors.PodpisManifestu;
        }

        Manifest = _json.DeserializeManifest(ManifestBytes);
        var listed = Manifest.Pliki.ToDictionary(p => p.Sciezka, StringComparer.Ordinal);
        var present = _entries.Keys.Where(k => k is not (BackupFormat.ManifestPath or BackupFormat.SignaturePath)).ToHashSet(StringComparer.Ordinal);
        if (!listed.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(present) || listed.Count != Manifest.Pliki.Count)
        {
            return BackupErrors.NiezgodnoscManifestu;
        }

        foreach (var (path, info) in listed)
        {
            var entry = _entries[path];
            if (entry.Length != info.Rozmiar)
            {
                return BackupErrors.NiezgodnoscSumy(path);
            }

            using var stream = entry.Open();
            var hash = Convert.ToHexStringLower(SHA256.HashData(stream));
            if (!string.Equals(hash, info.Sha256, StringComparison.Ordinal))
            {
                return BackupErrors.NiezgodnoscSumy(path);
            }

            // Nazwa pliku załącznika to jego SHA-256 (adresowanie treścią) — niezgodność wskazuje na podmianę.
            if (path.StartsWith("files/", StringComparison.Ordinal) && !string.Equals(path["files/".Length..], hash, StringComparison.Ordinal))
            {
                return BackupErrors.NiezgodnoscSumy(path);
            }
        }

        return true;
    }

    private static byte[] ReadBounded(ZipArchiveEntry entry, int max)
    {
        if (entry.Length > max)
        {
            throw new InvalidDataException("Wpis archiwum jest zbyt duży.");
        }

        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int n;
        while ((n = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + n > max)
            {
                throw new InvalidDataException("Wpis archiwum jest zbyt duży.");
            }

            buffer.Write(chunk, 0, n);
        }

        return buffer.ToArray();
    }
}

/// <summary>Kody błędów kopii i restore (stabilne, dla klientów).</summary>
public static class BackupErrors
{
    public static readonly Error Uszkodzone = Error.Validation("backup.uszkodzone", "Archiwum jest uszkodzone lub ma niedozwoloną strukturę.");
    public static readonly Error ZleHaslo = Error.Validation("backup.zle_haslo_lub_uszkodzone", "Nie udało się odszyfrować archiwum: błędne hasło albo plik został zmodyfikowany lub uszkodzony.");
    public static readonly Error PodpisManifestu = Error.Validation("backup.podpis_manifestu", "Podpis manifestu jest niepoprawny.");
    public static readonly Error NiezgodnoscManifestu = Error.Validation("backup.niezgodnosc_manifestu", "Lista plików w manifeście nie zgadza się z zawartością archiwum.");
    public static readonly Error ZaDuzoWpisow = Error.Validation("backup.za_duzo_wpisow", "Archiwum zawiera zbyt wiele wpisów.");
    public static readonly Error ZaDuzoPoRozpakowaniu = Error.Validation("backup.za_duzy_po_rozpakowaniu", "Archiwum po rozpakowaniu przekracza dozwolony rozmiar.");
    public static readonly Error ZaDuze = Error.Validation("backup.za_duze", "Plik archiwum przekracza dozwolony rozmiar.");
    public static readonly Error Niespojne = Error.Validation("backup.niespojne", "Dane w archiwum są niespójne (odwołanie do nieistniejącego wiersza).");
    public static readonly Error LancuchAudytu = Error.Validation("backup.lancuch_audytu", "Łańcuch audytu w archiwum nie przechodzi weryfikacji.");
    public static readonly Error NieIstnieje = Error.NotFound("backup.nie_istnieje", "Kopia zapasowa nie istnieje.");
    public static readonly Error RestoreNieIstnieje = Error.NotFound("backup.restore_nie_istnieje", "Operacja przywracania nie istnieje.");
    public static readonly Error NiegotowaDoPobrania = Error.Conflict("backup.niegotowa", "Kopia nie jest gotowa do pobrania.");
    public static readonly Error JuzPobrana = Error.Conflict("backup.juz_pobrana", "Plik kopii został już pobrany (pobranie jest jednorazowe); utwórz nową kopię.");
    public static readonly Error LimitKopii = Error.BusinessRule("backup.limit_kopii", "Osiągnięto limit aktywnych kopii zapasowych tenanta.");
    public static readonly Error BrakPliku = Error.Validation("backup.brak_pliku", "Brak pliku archiwum w żądaniu.");
    public static readonly Error TenantNiepusty = Error.Conflict("backup.tenant_niepusty", "Przywracanie jest możliwe wyłącznie do pustej firmy (bez danych poza rolami systemowymi i członkostwem właściciela).");
    public static readonly Error RestoreWToku = Error.Conflict("backup.restore_w_toku", "W tej firmie trwa już przywracanie.");
    public static readonly Error HasloWymagane = Error.Validation("backup.haslo_wymagane", "Hasło archiwum jest wymagane.");

    public static Error NiezgodnoscSumy(string path) =>
        Error.Validation("backup.niezgodnosc_sumy", $"Suma kontrolna pliku '{path}' nie zgadza się z manifestem — archiwum zostało zmodyfikowane.");

    public static Error NiezgodnaWersja(string co) =>
        Error.Validation("backup.niezgodna_wersja", $"Archiwum ma niezgodną wersję ({co}).");

    public static Error MalaIloscDanych(string co) => Error.Validation("backup.niepelne", $"Archiwum jest niekompletne ({co}).");
}

/// <summary>Walidacja progu liczby wpisów i limitu w konfiguracji (wywoływana przy starcie).</summary>
internal sealed class BackupOptionsValidator : IValidateOptions<BackupOptions>
{
    public ValidateOptionsResult Validate(string? name, BackupOptions options)
    {
        var errors = new List<string>();
        if (options.KdfIteracje < 100_000)
        {
            errors.Add("Backup:KdfIteracje musi wynosić co najmniej 100000.");
        }

        if (options.MaksRozmiarBajtow < 1024 || options.MaksRozmiarPoRozpakowaniuBajtow < 1024 || options.MaksWpisowWArchiwum < 4)
        {
            errors.Add("Backup: limity rozmiaru i liczby wpisów są zbyt małe.");
        }

        if (options.Usuwanie.Tryb is not (TrybUsuwaniaFirmy.PoOkresieRetencji or TrybUsuwaniaFirmy.PoPotwierdzeniuKopii))
        {
            errors.Add("Backup:Usuwanie:Tryb musi mieć wartość PoOkresieRetencji albo PoPotwierdzeniuKopii.");
        }

        if (options.Usuwanie.RetencjaLat is < 0)
        {
            errors.Add("Backup:Usuwanie:RetencjaLat nie może być ujemny.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
