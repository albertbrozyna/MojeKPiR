using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>
/// Klucze ES256 do podpisu JWT. Prywatne klucze w tabeli <c>identity_signing_keys</c> chronione przez Data Protection;
/// rotacja po <see cref="JwtOptions.KeyRotationInterval"/>, poprzednie klucze zostają w zbiorze weryfikacyjnym.
/// </summary>
public sealed class JwtKeyProvider(IServiceScopeFactory scopes, IDataProtectionProvider protection, TimeProvider time, IOptions<JwtOptions> options)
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
        if (records.Count == 0 || now - records[0].CreatedAt >= rotation)
        {
            var created = Create(protector, now);
            db.Set<SigningKeyRecord>().Add(created);
            db.SaveChanges();
            records.Insert(0, created);
        }

        var valid = records.Where(k => now - k.CreatedAt < rotation * 2).ToList();
        var keys = valid.Select(k => ToKey(k, protector)).ToList();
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

    private static ECDsaSecurityKey ToKey(SigningKeyRecord record, IDataProtector protector)
    {
        var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(protector.Unprotect(record.ProtectedPrivateKey)), out _);
        return new ECDsaSecurityKey(ecdsa) { KeyId = record.Id.ToString("N") };
    }

    private sealed record KeySet(SigningCredentials Signing, IReadOnlyCollection<SecurityKey> Validation);
}
