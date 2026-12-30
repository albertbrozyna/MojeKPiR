using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MojeKpir.Application.RaportZgodnosci;

public sealed record ManifestPlikuRaportu(string Sciezka, long Rozmiar, string Sha256);

public sealed record ManifestSekcjiRaportu(
    string Kod, string Etykieta, string Status, string? Blad, IReadOnlyList<string> Ostrzezenia, IReadOnlyDictionary<string, string> Metadane);

/// <summary>Manifest pakietu (<c>manifest.json</c>): okres, tenant, sekcje i SHA-256 każdego pliku. Podpis HMAC obejmuje dokładnie bajty tego pliku.</summary>
public sealed record ManifestRaportuZgodnosci(
    int WersjaFormatu, Guid RaportId, Guid TenantId, string FirmaNazwa, DateOnly Od, DateOnly Do, DateTimeOffset WygenerowanoO, string Strefa, bool Kompletny,
    IReadOnlyList<ManifestSekcjiRaportu> Sekcje, IReadOnlyList<ManifestPlikuRaportu> Pliki);

/// <summary>Serializacja manifestu (System.Text.Json wolno stosować tylko w Infrastructure).</summary>
public interface IRaportZgodnosciJson
{
    byte[] Serialize(ManifestRaportuZgodnosci manifest);

    /// <summary>Parsuje manifest; niepoprawny JSON albo brak wymaganych pól → <c>null</c>.</summary>
    ManifestRaportuZgodnosci? Parse(byte[] json);

    /// <summary>Jeden wpis NDJSON/JSON dla raportu weryfikacji łańcucha audytu i podobnych dokumentów pomocniczych.</summary>
    byte[] SerializeObject(IReadOnlyDictionary<string, object?> values);
}

public static class FormatPakietuZgodnosci
{
    public const int Wersja = 1;
    public const string ManifestPath = "manifest.json";
    public const string SignaturePath = "manifest.sig";

    public static readonly Regex Entry = new(
        "^(manifest\\.json|manifest\\.sig|[a-z][a-z0-9-]{0,39}/[a-z0-9][a-z0-9._-]{0,119}(/[a-z0-9][a-z0-9._-]{0,119})?)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static byte[] ManifestKey(byte[] signingKey) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, signingKey, 32, salt: null, info: "mojekpir-compliance-manifest-v1"u8.ToArray());

    public static string Sign(byte[] signingKey, byte[] manifestBytes) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(ManifestKey(signingKey), manifestBytes));

    public static string Sha256Hex(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));
}

/// <summary>Budowa pakietu ZIP w pamięci z limitem rozmiaru, SHA-256 każdego pliku i podpisem HMAC manifestu.</summary>
internal sealed class PakietZgodnosciWriter : IDisposable
{
    private readonly MemoryStream _buffer = new();
    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ManifestPlikuRaportu> _entries = new(StringComparer.Ordinal);
    private readonly long _maxBytes;
    private long _total;
    private bool _finished;

    public PakietZgodnosciWriter(long maxBytes)
    {
        _maxBytes = maxBytes;
        _zip = new ZipArchive(_buffer, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8);
    }

    public IReadOnlyCollection<ManifestPlikuRaportu> Entries => _entries.Values;

    public IComplianceFiles ForSection(string section) => new SectionFiles(this, section);

    public async Task AddAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        if (!FormatPakietuZgodnosci.Entry.IsMatch(path) || path is FormatPakietuZgodnosci.ManifestPath or FormatPakietuZgodnosci.SignaturePath)
        {
            throw new InvalidOperationException($"Niedozwolona ścieżka pliku w pakiecie: {path}");
        }

        if (_entries.ContainsKey(path))
        {
            throw new InvalidOperationException($"Plik {path} został już dodany do pakietu.");
        }

        Budget(content.LongLength);
        await WriteAsync(path, content, cancellationToken).ConfigureAwait(false);
        _entries[path] = new ManifestPlikuRaportu(path, content.LongLength, FormatPakietuZgodnosci.Sha256Hex(content));
    }

    /// <summary>Dopisuje manifest i podpis; zwraca bajty manifestu.</summary>
    public async Task<byte[]> AddManifestAsync(byte[] manifest, byte[] signingKey, CancellationToken cancellationToken)
    {
        Budget(manifest.LongLength);
        await WriteAsync(FormatPakietuZgodnosci.ManifestPath, manifest, cancellationToken).ConfigureAwait(false);
        await WriteAsync(FormatPakietuZgodnosci.SignaturePath, Encoding.ASCII.GetBytes(FormatPakietuZgodnosci.Sign(signingKey, manifest)), cancellationToken).ConfigureAwait(false);
        return manifest;
    }

    public byte[] Finish()
    {
        _zip.Dispose();
        _finished = true;
        return _buffer.ToArray();
    }

    public void Dispose()
    {
        if (!_finished)
        {
            _zip.Dispose();
        }

        _buffer.Dispose();
    }

    private async Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var entry = _zip.CreateEntry(path, CompressionLevel.Optimal);
        var stream = entry.Open();
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
        }
    }

    private void Budget(long bytes)
    {
        _total += bytes;
        if (_total > _maxBytes)
        {
            throw new PakietZgodnosciLimitException();
        }
    }

    private sealed class SectionFiles(PakietZgodnosciWriter writer, string section) : IComplianceFiles
    {
        public async Task AddAsync(string path, byte[] content, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(path);
            ArgumentNullException.ThrowIfNull(content);
            if (!ComplianceNames.File.IsMatch(path))
            {
                throw new InvalidOperationException($"Niedozwolona nazwa pliku sekcji {section}: {path}");
            }

            await writer.AddAsync($"{section}/{path}", content, cancellationToken).ConfigureAwait(false);
        }
    }
}

public sealed class PakietZgodnosciLimitException() : Exception("Pakiet przekracza dozwolony rozmiar.");

/// <summary>Wynik weryfikacji pakietu: <see cref="Ok"/> tylko, gdy podpis HMAC i skróty wszystkich plików się zgadzają i nie ma plików spoza manifestu.</summary>
public sealed record WynikWeryfikacjiPakietu(bool Ok, bool PodpisPoprawny, int SprawdzonoPlikow, IReadOnlyList<string> Problemy);

public static class WeryfikatorPakietuZgodnosci
{
    private const int MaxEntries = 20_000;

    /// <summary>Odczytuje i parsuje manifest z archiwum (bez sprawdzania podpisu) — potrzebne do ustalenia, którym kluczem go zweryfikować.</summary>
    public static ManifestRaportuZgodnosci? ReadManifest(byte[] archive, IRaportZgodnosciJson json)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var zip = new ZipArchive(new MemoryStream(archive, writable: false), ZipArchiveMode.Read, leaveOpen: false, Encoding.UTF8);
            var entry = zip.GetEntry(FormatPakietuZgodnosci.ManifestPath);
            return entry is null || entry.Length > 8 * 1024 * 1024 ? null : json.Parse(ReadAll(entry));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    public static WynikWeryfikacjiPakietu Verify(byte[] archive, byte[] signingKey, IRaportZgodnosciJson json, long maxUncompressedBytes = 1024L * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(signingKey);
        ArgumentNullException.ThrowIfNull(json);
        var problems = new List<string>();
        try
        {
            using var zip = new ZipArchive(new MemoryStream(archive, writable: false), ZipArchiveMode.Read, leaveOpen: false, Encoding.UTF8);
            if (zip.Entries.Count > MaxEntries)
            {
                return new WynikWeryfikacjiPakietu(false, false, 0, ["raport_zgodnosci.weryfikacja.za_duzo_plikow"]);
            }

            if (zip.Entries.Sum(e => e.Length) > maxUncompressedBytes)
            {
                return new WynikWeryfikacjiPakietu(false, false, 0, ["raport_zgodnosci.weryfikacja.za_duzy_po_rozpakowaniu"]);
            }

            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (var entry in zip.Entries)
            {
                if (!FormatPakietuZgodnosci.Entry.IsMatch(entry.FullName) || !entries.TryAdd(entry.FullName, entry))
                {
                    problems.Add($"raport_zgodnosci.weryfikacja.niedozwolony_wpis:{Truncate(entry.FullName)}");
                }
            }

            if (!entries.TryGetValue(FormatPakietuZgodnosci.ManifestPath, out var manifestEntry) || !entries.TryGetValue(FormatPakietuZgodnosci.SignaturePath, out var signatureEntry))
            {
                problems.Add("raport_zgodnosci.weryfikacja.brak_manifestu");
                return new WynikWeryfikacjiPakietu(false, false, 0, problems);
            }

            var manifestBytes = ReadAll(manifestEntry);
            var expected = FormatPakietuZgodnosci.Sign(signingKey, manifestBytes);
            var actual = Encoding.ASCII.GetString(ReadAll(signatureEntry)).Trim();
            var signatureOk = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(actual));
            if (!signatureOk)
            {
                problems.Add("raport_zgodnosci.weryfikacja.podpis");
            }

            var manifest = json.Parse(manifestBytes);
            if (manifest is null)
            {
                problems.Add("raport_zgodnosci.weryfikacja.manifest_niepoprawny");
                return new WynikWeryfikacjiPakietu(false, signatureOk, 0, problems);
            }

            var checkedFiles = 0;
            var declared = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in manifest.Pliki)
            {
                declared.Add(file.Sciezka);
                if (!entries.TryGetValue(file.Sciezka, out var entry))
                {
                    problems.Add($"raport_zgodnosci.weryfikacja.brak_pliku:{Truncate(file.Sciezka)}");
                    continue;
                }

                var content = ReadAll(entry);
                checkedFiles++;
                if (content.LongLength != file.Rozmiar || !string.Equals(FormatPakietuZgodnosci.Sha256Hex(content), file.Sha256, StringComparison.Ordinal))
                {
                    problems.Add($"raport_zgodnosci.weryfikacja.zmieniony_plik:{Truncate(file.Sciezka)}");
                }
            }

            foreach (var name in entries.Keys.Where(n => n is not (FormatPakietuZgodnosci.ManifestPath or FormatPakietuZgodnosci.SignaturePath) && !declared.Contains(n)))
            {
                problems.Add($"raport_zgodnosci.weryfikacja.plik_spoza_manifestu:{Truncate(name)}");
            }

            return new WynikWeryfikacjiPakietu(problems.Count == 0, signatureOk, checkedFiles, problems);
        }
        catch (InvalidDataException)
        {
            return new WynikWeryfikacjiPakietu(false, false, 0, ["raport_zgodnosci.weryfikacja.uszkodzone_zip"]);
        }
    }

    private static string Truncate(string text) => text.Length <= 120 ? text : text[..120];

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            // Rozmiar z nagłówka ZIP bywa zafałszowany — nie czytamy więcej niż zadeklarowano.
            if (buffer.Length + read > entry.Length)
            {
                throw new InvalidDataException("Wpis ZIP większy niż zadeklarowano.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
