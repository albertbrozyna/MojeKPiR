using System.Security.Cryptography;
using System.Text;

namespace MojeKpir.Application.Identity.Sessions;

/// <summary>Nieprzezroczysty refresh token: 256 bitów losowości, w bazie wyłącznie hash SHA-256.</summary>
public static class RefreshTokenSecret
{
    public static string Generate() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
