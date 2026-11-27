using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Paging;

namespace MojeKpir.Infrastructure.Persistence;

public sealed class CursorOptions
{
    public const string Section = "Pagination";

    /// <summary>Klucz HMAC podpisu kursora (min. 32 bajty po dekodowaniu base64).</summary>
    public string CursorKey { get; set; } = string.Empty;
}

/// <summary>Kursor podpisany HMAC-SHA256; zmanipulowany lub przeterminowany ładunek daje null (nigdy wyjątek).</summary>
internal sealed class CursorCodec(IOptions<CursorOptions> options) : ICursorCodec
{
    private readonly byte[] _key = DecodeKey(options.Value.CursorKey);

    public string Encode(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var signature = HMACSHA256.HashData(_key, payloadBytes);
        var combined = new byte[payloadBytes.Length + signature.Length];
        payloadBytes.CopyTo(combined, 0);
        signature.CopyTo(combined, payloadBytes.Length);
        return Base64UrlEncode(combined);
    }

    public string? Decode(string cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        byte[] combined;
        try
        {
            combined = Base64UrlDecode(cursor);
        }
        catch (FormatException)
        {
            return null;
        }

        if (combined.Length <= 32)
        {
            return null;
        }

        var payloadBytes = combined[..^32];
        var signature = combined[^32..];
        var expected = HMACSHA256.HashData(_key, payloadBytes);
        return CryptographicOperations.FixedTimeEquals(signature, expected) ? Encoding.UTF8.GetString(payloadBytes) : null;
    }

    private static byte[] DecodeKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("Brak Pagination:CursorKey w konfiguracji.");
        }

        var decoded = Convert.FromBase64String(key);
        return decoded.Length >= 32 ? decoded : throw new InvalidOperationException("Pagination:CursorKey musi mieć co najmniej 32 bajty po dekodowaniu base64.");
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - (padded.Length % 4)) % 4);
        return Convert.FromBase64String(padded);
    }
}
