using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Mfa;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Identity.Mfa;

internal sealed class KonfiguracjaMfaConfiguration : IEntityTypeConfiguration<KonfiguracjaMfa>
{
    public void Configure(EntityTypeBuilder<KonfiguracjaMfa> builder)
    {
        builder.ToTable("mfa_konfiguracje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.SekretZaszyfrowany).HasMaxLength(512);
        builder.Property<List<string>>("_kodyOdzyskiwania").HasColumnName("kody_odzyskiwania").HasColumnType("text[]");
        builder.Ignore(x => x.PozostaleKodyOdzyskiwania);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.UserId).IsUnique();
    }
}

internal sealed class MfaRepository(AppDbContext db) : IMfaRepository
{
    public void Add(KonfiguracjaMfa configuration) => db.Set<KonfiguracjaMfa>().Add(configuration);

    public void Remove(KonfiguracjaMfa configuration) => db.Set<KonfiguracjaMfa>().Remove(configuration);

    public async Task<KonfiguracjaMfa?> GetAsync(UserId userId, CancellationToken cancellationToken) =>
        await db.Set<KonfiguracjaMfa>().FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken).ConfigureAwait(false);

    public async Task<bool> IsEnabledAsync(UserId userId, CancellationToken cancellationToken) =>
        await db.Set<KonfiguracjaMfa>().AnyAsync(c => c.UserId == userId && c.Potwierdzona, cancellationToken).ConfigureAwait(false);
}

/// <summary>TOTP wg RFC 6238 (HMAC-SHA1, 30 s, 6 cyfr), okno tolerancji ±1 krok; sekret w base32.</summary>
internal sealed class TotpService : ITotp
{
    private const int Digits = 6;
    private const int StepSeconds = 30;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public string GenerateSecret() => Base32Encode(RandomNumberGenerator.GetBytes(20));

    public string OtpAuthUri(string accountLabel, string secret) =>
        $"otpauth://totp/MojeKPiR:{Uri.EscapeDataString(accountLabel)}?secret={secret}&issuer=MojeKPiR&algorithm=SHA1&digits={Digits}&period={StepSeconds}";

    public long? Verify(string secret, string code, DateTimeOffset now)
    {
        var normalized = code.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (normalized.Length != Digits || !normalized.All(char.IsAsciiDigit))
        {
            return null;
        }

        var key = Base32Decode(secret);
        var current = now.ToUnixTimeSeconds() / StepSeconds;
        long? match = null;
        for (var offset = -1; offset <= 1; offset++)
        {
            var step = current + offset;
            var expected = Compute(key, step);

            // Porównanie w czasie stałym; bierzemy najnowszy pasujący krok.
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(normalized)))
            {
                match = step;
            }
        }

        return match;
    }

    /// <summary>Wektory testowe RFC 6238. SHA-1 wymagany przez standard i domyślną konfigurację aplikacji uwierzytelniających (nie służy do ochrony haseł).</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "RFC 6238/4226 — HMAC-SHA1 jest domyślnym algorytmem TOTP obsługiwanym przez aplikacje uwierzytelniające.")]
    internal static string Compute(byte[] key, long step, int digits = Digits)
    {
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % (int)Math.Pow(10, digits)).ToString(new string('0', digits), System.Globalization.CultureInfo.InvariantCulture);
    }

    internal static string Base32Encode(byte[] data)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return sb.ToString();
    }

    internal static byte[] Base32Decode(string value)
    {
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in value.TrimEnd('=').ToUpperInvariant())
        {
            var index = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (index < 0)
            {
                throw new FormatException("Niepoprawny znak base32.");
            }

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return [.. bytes];
    }
}

/// <summary>Token pośredni MFA: ważny kilka minut, podpisany/szyfrowany przez Data Protection (ograniczony czasowo), zawiera tylko id użytkownika.</summary>
internal sealed class MfaChallengeTokens(IDataProtectionProvider protection) : IMfaChallengeTokens
{
    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector("MojeKpir.MfaChallenge.v1").ToTimeLimitedDataProtector();

    public string Create(UserId userId, TimeSpan lifetime) => _protector.Protect(userId.Value.ToString("N"), lifetime);

    public UserId? Validate(string token)
    {
        try
        {
            return Guid.TryParseExact(_protector.Unprotect(token), "N", out var id) ? new UserId(id) : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>Czy użytkownik ma rolę Owner/Accountant w którejkolwiek firmie — role są objęte RLS, więc sprawdzamy firmę po firmie (osobny scope z kontekstem).</summary>
internal sealed class PrivilegedRoleChecker(IServiceScopeFactory scopes) : IPrivilegedRoleChecker
{
    public async Task<bool> HasPrivilegedRoleAnywhereAsync(UserId userId, CancellationToken cancellationToken)
    {
        IReadOnlyList<MojaFirma> firms;
        using (var scope = scopes.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(null, userId);
            firms = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListForUserAsync(userId, cancellationToken).ConfigureAwait(false);
        }

        foreach (var firm in firms.Where(f => f.Czlonkostwo == MojeKpir.Domain.Tenancy.StatusCzlonkostwa.Aktywne))
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(firm.TenantId), userId);
            var member = await sp.GetRequiredService<ICzlonkostwoRepository>().GetAsync(userId, cancellationToken).ConfigureAwait(false);
            if (member is null)
            {
                continue;
            }

            var roles = await sp.GetRequiredService<IRolaRepository>().ListAsync(cancellationToken).ConfigureAwait(false);
            if (roles.Any(r => member.Role.Contains(r.Id.Value) && r.KodSzablonu is SystemRoles.Owner or SystemRoles.Accountant))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Re-szyfrowanie sekretów TOTP po rotacji DEK systemowego (dane globalne, niezależne od tenanta).</summary>
internal sealed class MfaSecretReencryptor(IServiceScopeFactory scopes, IFieldEncryptor encryptor) : IReencryptable
{
    public string Name => "mfa-totp";

    public IReadOnlyCollection<string> Kolumny => ["mfa_konfiguracje.sekret_zaszyfrowany"];

    public bool Systemowe => true;

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.Set<KonfiguracjaMfa>().ToListAsync(cancellationToken).ConfigureAwait(false);
        var done = 0;
        foreach (var row in rows)
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(row.SekretZaszyfrowany, null, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(null, "mfa-totp", row.UserId.Value.ToString());
            var plain = await encryptor.DecryptAsync(row.SekretZaszyfrowany, context, cancellationToken).ConfigureAwait(false);
            row.ZmienSekret(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
