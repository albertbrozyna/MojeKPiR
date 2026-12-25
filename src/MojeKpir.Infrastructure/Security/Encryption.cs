using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using Npgsql;

namespace MojeKpir.Infrastructure.Security;

public sealed class KeyOptions
{
    public const string Section = "Keys:Local";

    /// <summary>Plik z KEK (chroniony Data Protection). Wolumen trwały — utrata pliku = utrata danych (backup w OPERATIONS).</summary>
    public string Path { get; set; } = "keys/kek.bin";

    public int DekCacheSeconds { get; set; } = 300;
}

/// <summary>
/// KEK przechowywany lokalnie w pliku (chronionym ASP.NET Data Protection), generowany przy pierwszym użyciu, wersjonowany.
/// Rotacja dopisuje wersję (stare zostają do odwijania istniejących DEK); inne instancje wczytują plik ponownie po zmianie daty modyfikacji.
/// </summary>
internal sealed partial class LocalKeyProvider(IDataProtectionProvider protection, IOptions<KeyOptions> options, ILogger<LocalKeyProvider> logger) : IKeyProvider
{
    private const string Purpose = "MojeKpir.Kek.v1";
    private static readonly TimeSpan BlokadaTimeout = TimeSpan.FromSeconds(10);
    private readonly object _lock = new();
    private KekFile? _file;
    private DateTime _stamp;

    public int CurrentVersion => Load().Current;

    private string FilePath => Path.GetFullPath(options.Value.Path);

    public (byte[] Klucz, int Wersja) WrapKey(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var file = Load();
        var kek = Convert.FromBase64String(file.Keys[file.Current]);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[key.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(kek, 16);
        aes.Encrypt(nonce, key, cipher, tag);
        return ([.. nonce, .. cipher, .. tag], file.Current);
    }

    public byte[] UnwrapKey(byte[] wrapped, int kekVersion)
    {
        ArgumentNullException.ThrowIfNull(wrapped);
        var file = Load();
        if (!file.Keys.TryGetValue(kekVersion, out var base64))
        {
            throw new CryptographicException($"Brak wersji KEK {kekVersion}.");
        }

        var nonce = wrapped.AsSpan(0, 12);
        var tag = wrapped.AsSpan(wrapped.Length - 16);
        var cipher = wrapped.AsSpan(12, wrapped.Length - 28);
        var key = new byte[cipher.Length];
        using var aes = new AesGcm(Convert.FromBase64String(base64), 16);
        aes.Decrypt(nonce, cipher, tag, key);
        return key;
    }

    public int Rotate()
    {
        lock (_lock)
        {
            using var blokada = Zablokuj();
            _file = null;
            var current = Load(blokada);
            var next = current.Keys.Keys.Max() + 1;
            var file = new KekFile { Current = next, Keys = new(current.Keys) { [next] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) } };
            Save(file);
            return next;
        }
    }

    private KekFile Load(FileStream? blokada = null)
    {
        lock (_lock)
        {
            var path = FilePath;
            if (_file is not null && File.GetLastWriteTimeUtc(path) == _stamp)
            {
                return _file;
            }

            if (File.Exists(path))
            {
                return Read(path, blokada);
            }

            if (_file is not null)
            {
                // Plik zniknął w trakcie pracy (np. odłączony wolumen): utworzenie nowego KEK odcięłoby wszystkie dane.
                throw new InvalidOperationException("Plik KEK zniknął — przywróć go z kopii.");
            }

            using var wlasna = blokada is null ? Zablokuj() : null;
            if (File.Exists(path))
            {
                return Read(path, blokada ?? wlasna); // inna instancja utworzyła plik w międzyczasie
            }

            Save(new KekFile { Current = 1, Keys = new() { [1] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) } });
            return _file!;
        }
    }

    /// <summary>
    /// Unieważnienie kluczy Data Protection po incydencie nie może odciąć KEK (a z nim wszystkich danych), dlatego odczyt przyjmuje także klucz unieważniony,
    /// po czym plik jest od razu zapisywany pod bieżącym kluczem.
    /// </summary>
    private KekFile Read(string path, FileStream? blokada)
    {
        var stamp = File.GetLastWriteTimeUtc(path);
        var protector = (IPersistedDataProtector)protection.CreateProtector(Purpose);
        var json = protector.DangerousUnprotect(WebEncoders.Base64UrlDecode(File.ReadAllText(path)), ignoreRevocationErrors: true, out _, out var wasRevoked);
        var file = JsonSerializer.Deserialize<KekFile>(json) ?? throw new InvalidOperationException("Pusty plik KEK.");
        (_file, _stamp) = (file, stamp);
        if (wasRevoked)
        {
            LogKluczUniewazniony();
            using var wlasna = blokada is null ? Zablokuj() : null;
            if (File.GetLastWriteTimeUtc(path) != stamp)
            {
                return Read(path, blokada ?? wlasna);
            }

            Save(file);
        }

        return file;
    }

    /// <summary>Zapis atomowy: przerwany zapis nie może zostawić uszkodzonego KEK.</summary>
    private void Save(KekFile file)
    {
        var path = FilePath;
        var temp = path + ".tmp";
        var tresc = protection.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(file));
        var opcje = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            opcje.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(temp, opcje))
        {
            stream.Write(Encoding.UTF8.GetBytes(tresc));
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
        (_file, _stamp) = (file, File.GetLastWriteTimeUtc(path));
    }

    /// <summary>Blokada między instancjami: dwie równoległe rotacje zgubiłyby jedną z wersji KEK razem z owiniętymi nią kluczami.</summary>
    private FileStream Zablokuj()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var start = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (Stopwatch.GetElapsedTime(start) < BlokadaTimeout)
            {
                Thread.Sleep(50);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Plik KEK był chroniony unieważnionym kluczem Data Protection — zapisano go pod bieżącym kluczem")]
    private partial void LogKluczUniewazniony();

    private sealed class KekFile
    {
        public int Current { get; set; }

        public Dictionary<int, string> Keys { get; set; } = [];
    }
}

internal sealed class InstanceKeyRevocation(IKeyManager manager, TimeProvider time) : IInstanceKeyRevocation
{
    public void RevokeAll() => manager.RevokeAllKeys(time.GetUtcNow(), "Unieważnienie przez administratora instancji");
}

internal sealed class EncryptionKeyRecord
{
    public Guid Id { get; set; }

    /// <summary><c>null</c> = DEK systemowy.</summary>
    public Guid? TenantId { get; set; }

    public int Wersja { get; set; }

    public byte[] ZaszyfrowanyDek { get; set; } = [];

    public int KekWersja { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class EncryptionKeyConfiguration : IEntityTypeConfiguration<EncryptionKeyRecord>
{
    public void Configure(EntityTypeBuilder<EncryptionKeyRecord> builder)
    {
        builder.ToTable("encryption_keys");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Status).HasMaxLength(16);
        builder.HasIndex(x => new { x.TenantId, x.Wersja }).IsUnique().AreNullsDistinct(false);
    }
}

/// <summary>
/// Szyfrowanie kopertowe (ADR-018): DEK per tenant i systemowy w <c>encryption_keys</c> owinięte KEK; AES-256-GCM, nonce 96 bit,
/// AAD = tenant|cel|rekord; format <c>v1.{wersjaDek}.{nonce}.{ciphertext+tag}</c> (base64url).
/// </summary>
internal sealed class EnvelopeEncryptionService(
    IServiceScopeFactory scopes, IKeyProvider keys, IMemoryCache cache, IOptions<KeyOptions> options, TimeProvider time)
    : IFieldEncryptor, IBlindIndexer, IDekRotation
{
    private const string Prefix = "v1";

    public async Task<string> EncryptAsync(string plaintext, EncryptionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(context);
        var (version, dek) = await ActiveDekAsync(context.Tenant, cancellationToken).ConfigureAwait(false);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(dek, 16))
        {
            aes.Encrypt(nonce, plain, cipher, tag, Aad(context));
        }

        CryptographicOperations.ZeroMemory(plain);
        return $"{Prefix}.{version}.{B64(nonce)}.{B64([.. cipher, .. tag])}";
    }

    public async Task<string> DecryptAsync(string protectedValue, EncryptionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(protectedValue);
        ArgumentNullException.ThrowIfNull(context);
        var parts = protectedValue.Split('.');
        if (parts.Length != 4 || parts[0] != Prefix || !int.TryParse(parts[1], out var version))
        {
            throw new CryptographicException("Nieprawidłowy format zaszyfrowanej wartości.");
        }

        var dek = await DekAsync(context.Tenant, version, cancellationToken).ConfigureAwait(false);
        var nonce = FromB64(parts[2]);
        var body = FromB64(parts[3]);
        if (nonce.Length != 12 || body.Length < 16)
        {
            throw new CryptographicException("Nieprawidłowa zaszyfrowana wartość.");
        }

        var plain = new byte[body.Length - 16];
        using var aes = new AesGcm(dek, 16);
        aes.Decrypt(nonce, body.AsSpan(0, plain.Length), body.AsSpan(plain.Length), plain, Aad(context));
        var text = Encoding.UTF8.GetString(plain);
        CryptographicOperations.ZeroMemory(plain);
        return text;
    }

    public async Task<bool> NeedsReencryptionAsync(string protectedValue, TenantId? tenant, CancellationToken cancellationToken)
    {
        var parts = protectedValue.Split('.');
        if (parts.Length != 4 || !int.TryParse(parts[1], out var version))
        {
            return true;
        }

        return version != (await ActiveDekAsync(tenant, cancellationToken).ConfigureAwait(false)).Version;
    }

    public async Task<string> ComputeAsync(string value, string purpose, TenantId? tenant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        // Klucz indeksu wyprowadzony z DEK pierwszej wersji (stabilny mimo rotacji DEK — indeks musi pozostać porównywalny).
        await ActiveDekAsync(tenant, cancellationToken).ConfigureAwait(false); // gwarantuje istnienie DEK tenanta
        var dek = await DekAsync(tenant, 1, cancellationToken).ConfigureAwait(false);
        var indexKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, dek, 32, salt: null, info: Encoding.UTF8.GetBytes($"blind-index:{purpose}"));
        return Convert.ToHexStringLower(HMACSHA256.HashData(indexKey, Encoding.UTF8.GetBytes(value)));
    }

    public async Task<int> RotateAsync(TenantId? tenant, CancellationToken cancellationToken)
    {
        using var scope = Scope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantGuid = tenant?.Value;
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var current = await db.Set<EncryptionKeyRecord>().Where(k => k.TenantId == tenantGuid).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (current.Count == 0)
        {
            return 0; // firma nic jeszcze nie zaszyfrowała (albo została usunięta) — klucz powstanie przy pierwszym użyciu
        }

        var next = current.Max(k => k.Wersja) + 1;
        foreach (var old in current.Where(k => k.Status == "Aktywny"))
        {
            old.Status = "Wycofywany";
        }

        db.Set<EncryptionKeyRecord>().Add(NewRecord(tenantGuid, next));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        cache.Remove(ActiveKey(tenant));
        return next;
    }

    public async Task<bool> RewrapAsync(TenantId? tenant, CancellationToken cancellationToken)
    {
        using var scope = Scope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantGuid = tenant?.Value;
        var records = await db.Set<EncryptionKeyRecord>().Where(k => k.TenantId == tenantGuid).ToListAsync(cancellationToken).ConfigureAwait(false);
        var current = keys.CurrentVersion;
        foreach (var record in records.Where(k => k.KekWersja != current))
        {
            var dek = keys.UnwrapKey(record.ZaszyfrowanyDek, record.KekWersja);
            (record.ZaszyfrowanyDek, record.KekWersja) = keys.WrapKey(dek);
            CryptographicOperations.ZeroMemory(dek);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return records.Exists(k => k.Status == "Wycofywany");
    }

    public async Task CloseAsync(TenantId? tenant, CancellationToken cancellationToken)
    {
        using var scope = Scope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantGuid = tenant?.Value;
        var records = await db.Set<EncryptionKeyRecord>().Where(k => k.TenantId == tenantGuid && k.Status != "Wycofany").ToListAsync(cancellationToken).ConfigureAwait(false);
        var active = records.Where(k => k.Status == "Aktywny").MaxBy(k => k.Wersja);

        // Inna instancja może jeszcze szyfrować poprzednim kluczem, dopóki nie wygaśnie jej pamięć podręczna.
        if (active is null || time.GetUtcNow() - active.CreatedAt < 2 * Ttl())
        {
            return;
        }

        foreach (var record in records.Where(k => k.Status == "Wycofywany"))
        {
            record.Status = "Wycofany";
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<(int Version, byte[] Key)> ActiveDekAsync(TenantId? tenant, CancellationToken ct)
    {
        if (cache.TryGetValue(ActiveKey(tenant), out int version))
        {
            return (version, await DekAsync(tenant, version, ct).ConfigureAwait(false));
        }

        using var scope = Scope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantGuid = tenant?.Value;
        var active = await db.Set<EncryptionKeyRecord>().AsNoTracking()
            .Where(k => k.TenantId == tenantGuid && k.Status == "Aktywny").OrderByDescending(k => k.Wersja).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (active is null)
        {
            try
            {
                var record = NewRecord(tenantGuid, 1);
                db.Set<EncryptionKeyRecord>().Add(record);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                active = record;
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Równoległe utworzenie DEK przez inne żądanie — odczytujemy zwycięzcę.
                db.ChangeTracker.Clear();
                active = await db.Set<EncryptionKeyRecord>().AsNoTracking()
                    .Where(k => k.TenantId == tenantGuid && k.Status == "Aktywny").OrderByDescending(k => k.Wersja).FirstAsync(ct).ConfigureAwait(false);
            }
        }

        cache.Set(ActiveKey(tenant), active.Wersja, Ttl());
        var dek = keys.UnwrapKey(active.ZaszyfrowanyDek, active.KekWersja);
        cache.Set(VersionKey(tenant, active.Wersja), dek, Ttl());
        return (active.Wersja, dek);
    }

    private async Task<byte[]> DekAsync(TenantId? tenant, int version, CancellationToken ct)
    {
        if (cache.TryGetValue(VersionKey(tenant, version), out byte[]? cached) && cached is not null)
        {
            return cached;
        }

        using var scope = Scope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantGuid = tenant?.Value;
        var record = await db.Set<EncryptionKeyRecord>().AsNoTracking()
            .FirstOrDefaultAsync(k => k.TenantId == tenantGuid && k.Wersja == version, ct).ConfigureAwait(false)
            ?? throw new CryptographicException("Nie znaleziono klucza DEK.");
        var dek = keys.UnwrapKey(record.ZaszyfrowanyDek, record.KekWersja);
        cache.Set(VersionKey(tenant, version), dek, Ttl());
        return dek;
    }

    private EncryptionKeyRecord NewRecord(Guid? tenant, int version)
    {
        var dek = RandomNumberGenerator.GetBytes(32);
        var (owiniety, kek) = keys.WrapKey(dek);
        var record = new EncryptionKeyRecord
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenant,
            Wersja = version,
            ZaszyfrowanyDek = owiniety,
            KekWersja = kek,
            Status = "Aktywny",
            CreatedAt = time.GetUtcNow(),
        };
        CryptographicOperations.ZeroMemory(dek);
        return record;
    }

    private IServiceScope Scope(TenantId? tenant)
    {
        var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant, null);
        return scope;
    }

    private TimeSpan Ttl() => TimeSpan.FromSeconds(Math.Max(1, options.Value.DekCacheSeconds));

    private static string ActiveKey(TenantId? tenant) => $"dek-active:{tenant?.Value:N}";

    private static string VersionKey(TenantId? tenant, int version) => $"dek:{tenant?.Value:N}:{version}";

    private static byte[] Aad(EncryptionContext context) =>
        Encoding.UTF8.GetBytes($"{context.Tenant?.Value.ToString("N") ?? "system"}|{context.Purpose}|{context.RecordId}");

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromB64(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '='));
    }
}
