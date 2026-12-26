using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Security;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Zalaczniki;

/// <summary>Treść przyjęta i zapisana w magazynie (zaszyfrowana), gotowa do utworzenia wersji załącznika.</summary>
internal sealed record ZapisanaTresc(string KluczObiektu, string KluczPlikuZaszyfrowany, string TypTresci, long Rozmiar, string Sha256, StatusSkanu StatusSkanu);

/// <summary>
/// Potok przyjęcia i odczytu treści: limit rozmiaru → SHA-256 → typ po sygnaturze (allowlista) → skan → szyfrowanie kluczem pliku
/// (owiniętym DEK tenanta) → magazyn pod kluczem = SHA-256 treści jawnej (adresowanie treścią i deduplikacja w obrębie tenanta).
/// Plaintext jest buforowany wyłącznie w pamięci (ograniczonej limitem rozmiaru), nigdy na dysku.
/// </summary>
internal sealed partial class ZalacznikiContent(
    IFileStorage storage, IFileCipher cipher, IVirusScanner scanner, IContentTypeDetector detector, IFieldEncryptor encryptor,
    IZalacznikRepository zalaczniki, IOptions<ZalacznikiOptions> options, ILogger<ZalacznikiContent> logger)
{
    public const string PurposeKlucz = "zalacznik-klucz";

    private const int HeadBytes = 8192;

    public static EncryptionContext Kontekst(TenantId tenant, string sha256) => new(tenant, PurposeKlucz, sha256);

    public async Task<Result<ZapisanaTresc>> ZapiszAsync(TenantId tenant, Stream upload, IWlascicielZalacznika wlasciciel, CancellationToken cancellationToken)
    {
        var opcje = options.Value;
        using var bufor = new MemoryStream();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var blok = new byte[81920];
        long suma = 0;
        int n;
        while ((n = await upload.ReadAsync(blok, cancellationToken).ConfigureAwait(false)) > 0)
        {
            suma += n;
            if (suma > opcje.MaksRozmiarBajtow)
            {
                return ZalacznikiSupport.ZaDuzy(opcje.MaksRozmiarBajtow);
            }

            hash.AppendData(blok.AsSpan(0, n));
            await bufor.WriteAsync(blok.AsMemory(0, n), cancellationToken).ConfigureAwait(false);
        }

        if (suma == 0)
        {
            return Error.Validation("zalaczniki.pusty_plik", "Plik jest pusty.");
        }

        var sha = Convert.ToHexStringLower(hash.GetHashAndReset());
        var typ = detector.Detect(bufor.GetBuffer().AsSpan(0, (int)Math.Min(suma, HeadBytes)));
        var dozwolone = typ is not null && opcje.DozwoloneTypy.Contains(typ, StringComparer.Ordinal) && wlasciciel.DozwoloneTypyTresci.Contains(typ);
        if (!dozwolone)
        {
            return ZalacznikiSupport.NiedozwolonyTyp;
        }

        var status = await SkanujAsync(bufor, opcje, cancellationToken).ConfigureAwait(false);
        if (status.IsFailure)
        {
            return status.Error;
        }

        var klucz = new StorageKey(tenant, sha);
        await zalaczniki.LockContentAsync(sha, cancellationToken).ConfigureAwait(false);
        var istniejaca = await zalaczniki.FindVersionBySha256Async(sha, cancellationToken).ConfigureAwait(false);
        var obiektIstnieje = await storage.ExistsAsync(klucz, cancellationToken).ConfigureAwait(false);
        if (istniejaca is null && obiektIstnieje)
        {
            // Sierota po wycofanej transakcji (obiekt bez wersji, klucz pliku utracony) — zapisujemy ponownie pod nowym kluczem.
            await storage.DeleteAsync(klucz, cancellationToken).ConfigureAwait(false);
        }

        string zaszyfrowanyKlucz;
        if (istniejaca is not null && obiektIstnieje)
        {
            // Ta sama treść w tym tenancie: obiekt i owinięty klucz pliku są współdzielone (AAD klucza = SHA-256 treści).
            zaszyfrowanyKlucz = istniejaca.KluczPlikuZaszyfrowany;
        }
        else
        {
            byte[] kluczPliku;
            if (istniejaca is not null)
            {
                kluczPliku = Convert.FromBase64String(await encryptor.DecryptAsync(istniejaca.KluczPlikuZaszyfrowany, Kontekst(tenant, sha), cancellationToken).ConfigureAwait(false));
                zaszyfrowanyKlucz = istniejaca.KluczPlikuZaszyfrowany;
            }
            else
            {
                kluczPliku = cipher.NewFileKey();
                zaszyfrowanyKlucz = await encryptor.EncryptAsync(Convert.ToBase64String(kluczPliku), Kontekst(tenant, sha), cancellationToken).ConfigureAwait(false);
            }

            bufor.Position = 0;
            await using var szyfrogram = cipher.Encrypt(bufor, kluczPliku);
            await storage.PutAsync(klucz, szyfrogram, cancellationToken).ConfigureAwait(false);
            CryptographicOperations.ZeroMemory(kluczPliku);
        }

        return new ZapisanaTresc(sha, zaszyfrowanyKlucz, typ!, suma, sha, status.Value);
    }

    /// <summary>Strumień jawnej treści wersji; weryfikuje SHA-256 na końcu odczytu (manipulacja w magazynie → wyjątek, połączenie jest zrywane).</summary>
    public async Task<Result<Stream>> OtworzAsync(WersjaZalacznika wersja, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wersja);
        var surowy = await storage.OpenReadAsync(new StorageKey(wersja.TenantId, wersja.KluczObiektu), cancellationToken).ConfigureAwait(false);
        if (surowy is null)
        {
            LogBrakObiektu(wersja.Id.Value, wersja.ZalacznikId.Value);
            return Error.Failure("zalaczniki.brak_pliku", "Treść załącznika jest niedostępna.");
        }

        var kluczPliku = Convert.FromBase64String(
            await encryptor.DecryptAsync(wersja.KluczPlikuZaszyfrowany, Kontekst(wersja.TenantId, wersja.Sha256), cancellationToken).ConfigureAwait(false));
        var jawny = cipher.Decrypt(surowy, kluczPliku);
        CryptographicOperations.ZeroMemory(kluczPliku);
        return new HashVerifyingStream(jawny, wersja.Sha256, wersja.Rozmiar);
    }

    /// <summary>
    /// Ponowny skan zapisanej treści wersji (po sygnaturach, które mogły się zmienić od uploadu). Treść jest odszyfrowywana strumieniowo i weryfikowana
    /// SHA-256; naruszenie integralności → błąd, niedostępny skaner → <c>zalaczniki.skaner_niedostepny</c> (niezależnie od <c>OdrzucajGdyNiedostepny</c>).
    /// </summary>
    public async Task<Result<StatusSkanu>> SkanujPonownieAsync(WersjaZalacznika wersja, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wersja);
        var strumien = await OtworzAsync(wersja, cancellationToken).ConfigureAwait(false);
        if (strumien.IsFailure)
        {
            return strumien.Error;
        }

        await using (strumien.Value.ConfigureAwait(false))
        {
            try
            {
                return await scanner.ScanAsync(strumien.Value, cancellationToken).ConfigureAwait(false) switch
                {
                    WynikSkanu.Zainfekowany => StatusSkanu.Zainfekowany,
                    WynikSkanu.Czysty => StatusSkanu.Czysty,
                    _ => StatusSkanu.Nieprzeskanowany,
                };
            }
            catch (InvalidDataException)
            {
                LogNaruszonaIntegralnosc(wersja.Id.Value, wersja.ZalacznikId.Value);
                return Error.Failure("zalaczniki.integralnosc", "Integralność treści załącznika została naruszona.");
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or System.Net.Sockets.SocketException or InvalidOperationException)
            {
                LogSkanerNiedostepny(ex);
                return Error.BusinessRule("zalaczniki.skaner_niedostepny", "Skaner antywirusowy jest niedostępny — skan nie został wykonany.");
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Naruszona integralność treści wersji {WersjaId} załącznika {ZalacznikId}")]
    private partial void LogNaruszonaIntegralnosc(Guid wersjaId, Guid zalacznikId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Brak obiektu w magazynie dla wersji {WersjaId} załącznika {ZalacznikId}")]
    private partial void LogBrakObiektu(Guid wersjaId, Guid zalacznikId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skaner antywirusowy jest niedostępny")]
    private partial void LogSkanerNiedostepny(Exception ex);

    private async Task<Result<StatusSkanu>> SkanujAsync(MemoryStream bufor, ZalacznikiOptions opcje, CancellationToken cancellationToken)
    {
        try
        {
            bufor.Position = 0;
            var wynik = await scanner.ScanAsync(bufor, cancellationToken).ConfigureAwait(false);
            bufor.Position = 0;
            return wynik switch
            {
                WynikSkanu.Zainfekowany => Error.BusinessRule("zalaczniki.wirus", "Plik został odrzucony przez skaner antywirusowy."),
                WynikSkanu.Czysty => StatusSkanu.Czysty,
                _ => StatusSkanu.Nieprzeskanowany,
            };
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            LogSkanerNiedostepny(ex);
            bufor.Position = 0;
            return opcje.Skaner.OdrzucajGdyNiedostepny
                ? Error.BusinessRule("zalaczniki.skaner_niedostepny", "Skaner antywirusowy jest niedostępny — plik nie został przyjęty.")
                : StatusSkanu.Nieprzeskanowany;
        }
    }
}

/// <summary>Opakowanie strumienia jawnej treści liczące SHA-256 i rozmiar; na końcu strumienia niezgodność → <see cref="InvalidDataException"/>.</summary>
internal sealed class HashVerifyingStream(Stream inner, string expectedSha256, long expectedLength) : Stream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long _read;
    private bool _verified;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => expectedLength;

    public override long Position
    {
        get => _read;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var n = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        Account(buffer.Span[..n], n);
        return n;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = inner.Read(buffer, offset, count);
        Account(buffer.AsSpan(offset, n), n);
        return n;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
            _hash.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync().ConfigureAwait(false);
        _hash.Dispose();
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private void Account(ReadOnlySpan<byte> data, int n)
    {
        if (n > 0)
        {
            _hash.AppendData(data);
            _read += n;
            return;
        }

        if (_verified)
        {
            return;
        }

        _verified = true;
        var sha = Convert.ToHexStringLower(_hash.GetHashAndReset());
        if (_read != expectedLength || !string.Equals(sha, expectedSha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Integralność załącznika naruszona: suma SHA-256 treści nie zgadza się z zapisaną.");
        }
    }
}
