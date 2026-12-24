using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Infrastructure.Ksef;

/// <summary>Jawne poświadczenie — żyje tylko w pamięci na czas uwierzytelnienia. Nie jest rekordem, żeby <c>ToString</c> i logi nie pokazały treści.</summary>
internal sealed class JawnePoswiadczenieKsef
{
    public string? Token { get; init; }

    public byte[]? Certyfikat { get; init; }

    /// <summary>Klucz prywatny PKCS#8.</summary>
    public byte[]? Klucz { get; init; }
}

/// <summary>
/// Poświadczenia KSeF: walidacja, sprowadzenie do jednej postaci i szyfrowanie kluczem firmy (AAD: firma | cel | połączenie). Hasło do pliku służy tylko do jego otwarcia
/// i nie jest zapisywane.
/// </summary>
internal sealed class SejfKsef(IFieldEncryptor encryptor) : ISejfKsef
{
    private const string Cel = "ksef.poswiadczenie";
    private const int MinRsa = 2048;
    private const int MinEc = 256;

    public static EncryptionContext Kontekst(TenantId tenant, PolaczenieKsefId polaczenie) => new(tenant, Cel, polaczenie.Value.ToString());

    public async Task<Result<(string Szyfrogram, OpisPoswiadczeniaKsef Opis)>> ZabezpieczAsync(
        DanePoswiadczeniaKsef dane, TenantId tenant, PolaczenieKsefId polaczenie, CancellationToken cancellationToken)
    {
        JawnePoswiadczenieKsef jawne;
        OpisPoswiadczeniaKsef opis;
        if (dane.Metoda == MetodaKsef.Token)
        {
            jawne = new JawnePoswiadczenieKsef { Token = dane.Token };
            opis = new OpisPoswiadczeniaKsef(Odcisk(Encoding.UTF8.GetBytes(dane.Token!)), null, null, null);
        }
        else
        {
            var odczyt = Odczytaj(dane);
            if (odczyt.IsFailure)
            {
                return odczyt.Error;
            }

            (jawne, opis) = odczyt.Value;
        }

        var tekst = JsonSerializer.Serialize(jawne);
        return (await encryptor.EncryptAsync(tekst, Kontekst(tenant, polaczenie), cancellationToken).ConfigureAwait(false), opis);
    }

    public async Task<JawnePoswiadczenieKsef> OtworzAsync(PolaczenieKsef p, CancellationToken cancellationToken) =>
        JsonSerializer.Deserialize<JawnePoswiadczenieKsef>(
            await encryptor.DecryptAsync(p.PoswiadczenieZaszyfrowane, Kontekst(p.TenantId, p.Id), cancellationToken).ConfigureAwait(false))!;

    internal static string Odcisk(byte[] dane) => Convert.ToHexString(SHA256.HashData(dane))[..16];

    private static Error Blad(string kod, string opis, string pole) => Error.Validation(kod, opis, new Dictionary<string, string[]> { [pole] = [opis] });

    private static Result<(JawnePoswiadczenieKsef, OpisPoswiadczeniaKsef)> Odczytaj(DanePoswiadczeniaKsef dane)
    {
        try
        {
            using var cert = dane.Klucz is null ? ZPkcs12(dane.Certyfikat!, dane.Haslo) : ZParyPlikow(dane.Certyfikat!, dane.Klucz, dane.Haslo);
            if (cert is null)
            {
                return Blad("ksef.certyfikat_bez_klucza", "Plik nie zawiera klucza prywatnego — dodaj go osobno albo użyj pliku .p12/.pfx.", "klucz");
            }

            using var rsa = cert.GetRSAPrivateKey();
            using var ec = cert.GetECDsaPrivateKey();
            var klucz = rsa is { KeySize: >= MinRsa } ? rsa.ExportPkcs8PrivateKey() : ec is { KeySize: >= MinEc } ? ec.ExportPkcs8PrivateKey() : null;
            return klucz is null
                ? Blad("ksef.certyfikat_klucz", "KSeF przyjmuje klucze RSA od 2048 bitów i EC od 256 bitów.", "certyfikat")
                : (new JawnePoswiadczenieKsef { Certyfikat = cert.RawData, Klucz = klucz },
                    new OpisPoswiadczeniaKsef(Odcisk(cert.RawData), Skroc(cert.Subject), new DateTimeOffset(cert.NotBefore.ToUniversalTime()), new DateTimeOffset(cert.NotAfter.ToUniversalTime())));
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or DecoderFallbackException)
        {
            // Bez treści wyjątku: mógłby zawierać fragment pliku.
            return Blad("ksef.certyfikat_nieczytelny", "Nie udało się odczytać certyfikatu — sprawdź plik, klucz i hasło.", "certyfikat");
        }
    }

    internal static string Skroc(string tekst) => tekst.Length <= 500 ? tekst : tekst[..500];

    internal static X509Certificate2? ZPkcs12(byte[] plik, string? haslo)
    {
        var kolekcja = X509CertificateLoader.LoadPkcs12Collection(plik, haslo, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
        var wybrany = kolekcja.FirstOrDefault(c => c.HasPrivateKey);
        foreach (var c in kolekcja.Where(c => !ReferenceEquals(c, wybrany)))
        {
            c.Dispose();
        }

        return wybrany;
    }

    /// <summary>Certyfikat KSeF pobiera się jako osobny plik .crt (PEM albo DER) i zaszyfrowany klucz .key.</summary>
    internal static X509Certificate2? ZParyPlikow(byte[] certyfikat, byte[] klucz, string? haslo)
    {
        using var publiczny = X509CertificateLoader.LoadCertificate(certyfikat);
        var pem = Encoding.UTF8.GetString(klucz);
        var jestPem = pem.Contains("-----BEGIN", StringComparison.Ordinal);
        if (publiczny.GetRSAPublicKey() is { } rsaPubliczny)
        {
            rsaPubliczny.Dispose();
            using var rsa = RSA.Create();
            Wczytaj(rsa);
            return publiczny.CopyWithPrivateKey(rsa);
        }

        using var ec = ECDsa.Create();
        Wczytaj(ec);
        return publiczny.CopyWithPrivateKey(ec);

        void Wczytaj(AsymmetricAlgorithm a)
        {
            var zaszyfrowany = !string.IsNullOrEmpty(haslo);
            if (jestPem && zaszyfrowany && pem.Contains("ENCRYPTED", StringComparison.Ordinal))
            {
                a.ImportFromEncryptedPem(pem, haslo);
            }
            else if (jestPem)
            {
                a.ImportFromPem(pem);
            }
            else if (zaszyfrowany)
            {
                a.ImportEncryptedPkcs8PrivateKey(haslo, klucz, out _);
            }
            else
            {
                a.ImportPkcs8PrivateKey(klucz, out _);
            }
        }
    }
}
