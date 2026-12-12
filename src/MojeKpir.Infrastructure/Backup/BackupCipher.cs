using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Security;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>
/// Szyfrowanie archiwum kopii. Plik: nagłówek jawny (<c>MKBK</c>, wersja, tryb, parametry KDF albo owinięty klucz) + strumień AES-256-GCM w porcjach
/// (<see cref="IFileCipher"/>: wykrywa zmianę, przestawienie i obcięcie). Tryb hasła: PBKDF2-HMAC-SHA512 (iteracje z konfiguracji, zapisane w nagłówku).
/// Tryb klucza tenanta: losowy klucz owinięty DEK tenanta źródłowego (<see cref="IFieldEncryptor"/>).
/// </summary>
internal sealed class BackupCipher(IFileCipher fileCipher, IFieldEncryptor encryptor, IOptions<BackupOptions> options) : IBackupCipher
{
    private const byte HeaderVersion = 1;
    private const byte ModePassword = 1;
    private const byte ModeTenantKey = 2;
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int MinIterations = 100_000;
    private const int MaxIterations = 5_000_000;
    private const string PurposeKey = "backup-klucz";
    private static readonly byte[] Magic = "MKBK"u8.ToArray();

    public async Task<BackupKey> CreateKeyAsync(TenantId tenant, Guid backupId, string? password, CancellationToken cancellationToken)
    {
        using var header = new MemoryStream();
        header.Write(Magic);
        header.WriteByte(HeaderVersion);
        if (password is not null)
        {
            var iterations = options.Value.KdfIteracje;
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            header.WriteByte(ModePassword);
            Span<byte> it = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(it, iterations);
            header.Write(it);
            header.Write(salt);
            return new BackupKey(Derive(password, salt, iterations), header.ToArray());
        }

        var key = RandomNumberGenerator.GetBytes(KeySize);
        var wrapped = Encoding.UTF8.GetBytes(await encryptor.EncryptAsync(Convert.ToBase64String(key), new EncryptionContext(tenant, PurposeKey, backupId.ToString()), cancellationToken).ConfigureAwait(false));
        header.WriteByte(ModeTenantKey);
        header.Write(tenant.Value.ToByteArray());
        header.Write(backupId.ToByteArray());
        Span<byte> length = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)wrapped.Length);
        header.Write(length);
        header.Write(wrapped);
        return new BackupKey(key, header.ToArray());
    }

    public Stream Encrypt(Stream plain, BackupKey key)
    {
        ArgumentNullException.ThrowIfNull(plain);
        ArgumentNullException.ThrowIfNull(key);
        return new PrefixedStream(key.Header, fileCipher.Encrypt(plain, key.Key));
    }

    public async Task<OtwarteArchiwum> OpenAsync(Stream archive, string? password, long maxPlainBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archive);
        try
        {
            var fixedPart = await ReadExactAsync(archive, 6, cancellationToken).ConfigureAwait(false);
            if (!fixedPart.AsSpan(0, 4).SequenceEqual(Magic) || fixedPart[4] != HeaderVersion)
            {
                throw new BackupCryptoException("To nie jest archiwum kopii zapasowej MojeKPiR.");
            }

            byte[] key;
            switch (fixedPart[5])
            {
                case ModePassword:
                    {
                        if (string.IsNullOrEmpty(password))
                        {
                            throw new BackupCryptoException("Archiwum wymaga hasła.");
                        }

                        var rest = await ReadExactAsync(archive, 4 + SaltSize, cancellationToken).ConfigureAwait(false);
                        var iterations = BinaryPrimitives.ReadInt32BigEndian(rest);
                        if (iterations is < MinIterations or > MaxIterations)
                        {
                            throw new BackupCryptoException("Niepoprawne parametry KDF w nagłówku archiwum.");
                        }

                        key = Derive(password, rest.AsSpan(4, SaltSize), iterations);
                        break;
                    }

                case ModeTenantKey:
                    {
                        var rest = await ReadExactAsync(archive, 16 + 16 + 2, cancellationToken).ConfigureAwait(false);
                        var tenant = new TenantId(new Guid(rest.AsSpan(0, 16)));
                        var backupId = new Guid(rest.AsSpan(16, 16));
                        var length = BinaryPrimitives.ReadUInt16BigEndian(rest.AsSpan(32, 2));
                        var wrapped = Encoding.UTF8.GetString(await ReadExactAsync(archive, length, cancellationToken).ConfigureAwait(false));
                        try
                        {
                            key = Convert.FromBase64String(await encryptor.DecryptAsync(wrapped, new EncryptionContext(tenant, PurposeKey, backupId.ToString()), cancellationToken).ConfigureAwait(false));
                        }
                        catch (Exception ex) when (ex is CryptographicException or FormatException or InvalidOperationException)
                        {
                            throw new BackupCryptoException("Klucz tenanta źródłowego jest niedostępny na tej instancji.", ex);
                        }

                        break;
                    }

                default:
                    throw new BackupCryptoException("Nieznany tryb szyfrowania archiwum.");
            }

            var plain = new MemoryStream();
            try
            {
                var decrypted = fileCipher.Decrypt(archive, key);
                await using (decrypted.ConfigureAwait(false))
                {
                    var buffer = new byte[81920];
                    int n;
                    while ((n = await decrypted.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        if (plain.Length + n > maxPlainBytes)
                        {
                            throw new BackupLimitException("Archiwum po odszyfrowaniu przekracza dozwolony rozmiar.");
                        }

                        plain.Write(buffer, 0, n);
                    }
                }
            }
            catch (Exception ex) when (ex is CryptographicException or InvalidDataException or EndOfStreamException)
            {
                await plain.DisposeAsync().ConfigureAwait(false);
                throw new BackupCryptoException("Błędne hasło albo archiwum zostało zmodyfikowane lub uszkodzone.", ex);
            }
            catch
            {
                await plain.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            plain.Position = 0;
            return new OtwarteArchiwum(plain, key);
        }
        catch (EndOfStreamException ex)
        {
            throw new BackupCryptoException("Archiwum jest obcięte lub uszkodzone.", ex);
        }
    }

    private static byte[] Derive(string password, ReadOnlySpan<byte> salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA512, KeySize);

    private static async Task<byte[]> ReadExactAsync(Stream stream, int count, CancellationToken cancellationToken)
    {
        var buffer = new byte[count];
        var read = 0;
        while (read < count)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, count - read), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                throw new EndOfStreamException();
            }

            read += n;
        }

        return buffer;
    }

    /// <summary>Strumień do odczytu: najpierw bajty nagłówka, potem strumień szyfrogramu.</summary>
    private sealed class PrefixedStream(byte[] prefix, Stream inner) : Stream
    {
        private int _offset;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_offset < prefix.Length)
            {
                var n = Math.Min(buffer.Length, prefix.Length - _offset);
                prefix.AsMemory(_offset, n).CopyTo(buffer);
                _offset += n;
                return n;
            }

            return await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_offset < prefix.Length)
            {
                var n = Math.Min(count, prefix.Length - _offset);
                Array.Copy(prefix, _offset, buffer, offset, n);
                _offset += n;
                return n;
            }

            return inner.Read(buffer, offset, count);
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
            }

            base.Dispose(disposing);
        }
    }
}
