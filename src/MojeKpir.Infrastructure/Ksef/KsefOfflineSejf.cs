using System.Buffers.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Ksef;

/// <summary>
/// Certyfikat KSeF typu Offline (<c>certyfikaty-KSeF.md</c>, <c>kody-qr.md</c>, 2026-12-24, V-06). W bazie jest tylko zaszyfrowany klucz prywatny (AAD: firma | cel | certyfikat);
/// klucz jawny żyje w pamięci na czas jednego podpisu.
/// </summary>
internal sealed class SejfCertyfikatuOffline(IFieldEncryptor encryptor) : ISejfCertyfikatuOffline
{
    private const string Cel = "ksef.certyfikat_offline";
    private const string P256 = "1.2.840.10045.3.1.7";
    private const string PrefiksRsa = "rsa:";
    private const string PrefiksEc = "ec:";
    private const int MinRsa = 2048;
    private const int MaksRsa = 4096;

    private static readonly RSASignaturePadding Pss = RSASignaturePadding.Pss;

    public static EncryptionContext Kontekst(TenantId tenant, CertyfikatOfflineKsefId id) => new(tenant, Cel, id.Value.ToString());

    public async Task<Result<ZabezpieczonyCertyfikatOffline>> ZabezpieczAsync(
        DaneCertyfikatuOffline dane, TenantId tenant, CertyfikatOfflineKsefId id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var odczyt = Odczytaj(dane);
        if (odczyt.IsFailure)
        {
            return odczyt.Error;
        }

        var (klucz, numer, opis) = odczyt.Value;
        return new ZabezpieczonyCertyfikatOffline(numer, await encryptor.EncryptAsync(klucz, Kontekst(tenant, id), cancellationToken).ConfigureAwait(false), opis);
    }

    public async Task<string> PodpiszAsync(CertyfikatOfflineKsef certyfikat, string tekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(certyfikat);
        var zapis = await encryptor.DecryptAsync(certyfikat.PoswiadczenieZaszyfrowane, Kontekst(certyfikat.TenantId, certyfikat.Id), cancellationToken).ConfigureAwait(false);
        var dane = Encoding.UTF8.GetBytes(tekst);
        var pkcs8 = Convert.FromBase64String(zapis[(zapis.IndexOf(':', StringComparison.Ordinal) + 1)..]);
        try
        {
            if (zapis.StartsWith(PrefiksRsa, StringComparison.Ordinal))
            {
                using var rsa = RSA.Create();
                rsa.ImportPkcs8PrivateKey(pkcs8, out _);

                // PSS w .NET: MGF1 z tym samym skrótem i sól długości skrótu, czyli 32 bajty — tak jak w dokumentacji.
                return Base64Url.EncodeToString(rsa.SignData(dane, HashAlgorithmName.SHA256, Pss));
            }

            using var ec = ECDsa.Create();
            ec.ImportPkcs8PrivateKey(pkcs8, out _);
            return Base64Url.EncodeToString(ec.SignData(dane, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    private static Error Blad(string kod, string opis, string pole) => Error.Validation(kod, opis, new Dictionary<string, string[]> { [pole] = [opis] });

    private static Result<(string Klucz, string Numer, OpisPoswiadczeniaKsef Opis)> Odczytaj(DaneCertyfikatuOffline dane)
    {
        try
        {
            using var cert = dane.Klucz is null ? SejfKsef.ZPkcs12(dane.Certyfikat, dane.Haslo) : SejfKsef.ZParyPlikow(dane.Certyfikat, dane.Klucz, dane.Haslo);
            if (cert is null)
            {
                return Blad("ksef.certyfikat_bez_klucza", "Plik nie zawiera klucza prywatnego — dodaj go osobno albo użyj pliku .p12/.pfx.", "klucz");
            }

            // Certyfikat Offline ma wyłącznie „Non-Repudiation”; „Digital Signature” oznacza certyfikat do logowania, którym nie wolno podpisywać KODU II.
            if (cert.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault()?.KeyUsages is not { } uzycie
                || !uzycie.HasFlag(X509KeyUsageFlags.NonRepudiation) || uzycie.HasFlag(X509KeyUsageFlags.DigitalSignature))
            {
                return Blad("ksef.certyfikat_rodzaj", "To nie jest certyfikat KSeF typu Offline.", "certyfikat");
            }

            using var rsa = cert.GetRSAPrivateKey();
            using var ec = cert.GetECDsaPrivateKey();
            var klucz = rsa is { KeySize: >= MinRsa and <= MaksRsa } ? PrefiksRsa + Zapis(rsa) : ec is not null && ec.ExportParameters(false).Curve.Oid.Value == P256 ? PrefiksEc + Zapis(ec) : null;
            if (klucz is null)
            {
                return Blad("ksef.certyfikat_klucz_offline", "Kod QR podpisuje się kluczem RSA od 2048 do 4096 bitów albo EC P-256.", "certyfikat");
            }

            return Zgodny(cert, rsa, ec)
                ? (klucz, cert.SerialNumber,
                    new OpisPoswiadczeniaKsef(
                        SejfKsef.Odcisk(cert.RawData), SejfKsef.Skroc(cert.Subject), new DateTimeOffset(cert.NotBefore.ToUniversalTime()), new DateTimeOffset(cert.NotAfter.ToUniversalTime())))
                : NiezgodnyKlucz();
        }
        catch (ArgumentException) when (dane.Klucz is not null)
        {
            // CopyWithPrivateKey: klucz innego certyfikatu albo innego rodzaju.
            return NiezgodnyKlucz();
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or DecoderFallbackException)
        {
            // Bez treści wyjątku: mógłby zawierać fragment pliku.
            return Blad("ksef.certyfikat_nieczytelny", "Nie udało się odczytać certyfikatu — sprawdź plik, klucz i hasło.", "certyfikat");
        }

        static Error NiezgodnyKlucz() => Blad("ksef.certyfikat_klucz_niezgodny", "Klucz prywatny nie pasuje do certyfikatu.", "klucz");
    }

    private static string Zapis(AsymmetricAlgorithm klucz)
    {
        var pkcs8 = klucz.ExportPkcs8PrivateKey();
        try
        {
            return Convert.ToBase64String(pkcs8);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    /// <summary>Podpis próbny sprawdzony kluczem publicznym z certyfikatu.</summary>
    private static bool Zgodny(X509Certificate2 cert, RSA? rsa, ECDsa? ec)
    {
        var proba = "KSeF"u8.ToArray();
        if (rsa is not null)
        {
            using var publiczny = cert.GetRSAPublicKey();
            return publiczny!.VerifyData(proba, rsa.SignData(proba, HashAlgorithmName.SHA256, Pss), HashAlgorithmName.SHA256, Pss);
        }

        using var publicznyEc = cert.GetECDsaPublicKey();
        return publicznyEc!.VerifyData(proba, ec!.SignData(proba, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256);
    }
}

/// <summary>Certyfikaty offline przy rotacji klucza firmy.</summary>
internal sealed class CertyfikatOfflineReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "ksef-certyfikat-offline";

    public IReadOnlyCollection<string> Kolumny => ["ksef_certyfikaty_offline.poswiadczenie_zaszyfrowane"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var zmienione = 0;

        // Najwyżej jeden certyfikat na środowisko, więc bez porcji.
        foreach (var c in await db.Set<CertyfikatOfflineKsef>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!await encryptor.NeedsReencryptionAsync(c.PoswiadczenieZaszyfrowane, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var kontekst = SejfCertyfikatuOffline.Kontekst(tenant, c.Id);
            var jawne = await encryptor.DecryptAsync(c.PoswiadczenieZaszyfrowane, kontekst, cancellationToken).ConfigureAwait(false);
            c.PodmienSzyfrogram(await encryptor.EncryptAsync(jawne, kontekst, cancellationToken).ConfigureAwait(false));
            zmienione++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return zmienione;
    }
}
