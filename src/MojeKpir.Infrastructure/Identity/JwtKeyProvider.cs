using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>
/// Klucze ES256 do podpisu JWT. Prywatne klucze w tabeli <c>identity_signing_keys</c> chronione przez Data Protection;
/// rotacja po <see cref="JwtOptions.KeyRotationInterval"/>, poprzednie klucze zostają w zbiorze weryfikacyjnym.
/// </summary>
public sealed partial class JwtKeyProvider(
    IServiceScopeFactory scopes, IDataProtectionProvider protection, TimeProvider time, IOptions<JwtOptions> options, ILogger<JwtKeyProvider> logger)
{
    private const string Purpose = "MojeKpir.Identity.JwtSigningKey.v1";
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(1);

    private readonly object _lock = new();
    private KeySet? _cached;
    private DateTimeOffset _loadedAt;

    public SigningCredentials SigningCredentials => Current().Signing;

    public IReadOnlyCollection<SecurityKey> ValidationKeys => Current().Validation;

    private KeySet Current()
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            if (_cached is null || now - _loadedAt > RefreshEvery)
            {
                _cached = Load(now);
                _loadedAt = now;
            }

            return _cached;
        }
    }

    private KeySet Load(DateTimeOffset now)
    {
        var rotation = options.Value.KeyRotationInterval;
        var protector = protection.CreateProtector(Purpose);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var records = db.Set<SigningKeyRecord>().AsNoTracking().OrderByDescending(k => k.CreatedAt).ToList();
        var keys = new List<ECDsaSecurityKey>();
        foreach (var record in records.Where(k => now - k.CreatedAt < rotation * 2))
        {
            if (TryToKey(record, protector) is { } key)
            {
                keys.Add(key);
            }
        }

        // Nowy klucz także wtedy, gdy najnowszego nie da się odczytać (unieważniony lub utracony klucz Data Protection) — inaczej nikt nie mógłby się zalogować.
        if (keys.Count == 0 || keys[0].KeyId != KeyId(records[0]) || now - records[0].CreatedAt >= rotation)
        {
            var created = Create(protector, now);
            db.Set<SigningKeyRecord>().Add(created);
            db.SaveChanges();
            keys.Insert(0, ToKey(created, protector));
        }

        return new KeySet(new SigningCredentials(keys[0], SecurityAlgorithms.EcdsaSha256), keys);
    }

    private static SigningKeyRecord Create(IDataProtector protector, DateTimeOffset now)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pkcs8 = ecdsa.ExportPkcs8PrivateKey();
        return new SigningKeyRecord
        {
            Id = Guid.CreateVersion7(),
            CreatedAt = now,
            ProtectedPrivateKey = protector.Protect(Convert.ToBase64String(pkcs8)),
        };
    }

    private ECDsaSecurityKey? TryToKey(SigningKeyRecord record, IDataProtector protector)
    {
        try
        {
            return ToKey(record, protector);
        }
        catch (CryptographicException ex)
        {
            LogKluczNieczytelny(ex, record.Id);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pominięto klucz podpisu JWT {KluczId}: nie da się go odczytać bieżącymi kluczami Data Protection")]
    private partial void LogKluczNieczytelny(Exception ex, Guid kluczId);

    private static string KeyId(SigningKeyRecord record) => record.Id.ToString("N");

    private static ECDsaSecurityKey ToKey(SigningKeyRecord record, IDataProtector protector)
    {
        var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(protector.Unprotect(record.ProtectedPrivateKey)), out _);
        return new ECDsaSecurityKey(ecdsa) { KeyId = KeyId(record) };
    }

    private sealed record KeySet(SigningCredentials Signing, IReadOnlyCollection<SecurityKey> Validation);
}
