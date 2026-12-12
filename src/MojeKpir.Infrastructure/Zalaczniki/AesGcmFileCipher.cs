using System.Buffers.Binary;
using System.Security.Cryptography;
using MojeKpir.Application.Zalaczniki;

namespace MojeKpir.Infrastructure.Zalaczniki;

/// <summary>
/// Szyfrowanie plików AES-256-GCM w porcjach (64 KiB jawnego tekstu + 16 B znacznika). Format: nagłówek 16 B
/// (<c>MKZ1</c>, rozmiar porcji, losowy prefiks nonce) i kolejne porcje; nonce = prefiks ‖ licznik porcji, AAD = nagłówek ‖ flaga „ostatnia porcja”.
/// Flaga w AAD wykrywa obcięcie pliku na granicy porcji; zmiana kolejności lub treści porcji psuje uwierzytelnienie (<see cref="CryptographicException"/>).
/// </summary>
internal sealed class AesGcmFileCipher : IFileCipher
{
    internal const int ChunkSize = 64 * 1024;
    internal const int TagSize = 16;
    internal const int NonceSize = 12;
    internal const int HeaderSize = 16;
    internal const int KeySize = 32;
    private static readonly byte[] Magic = "MKZ1"u8.ToArray();

    public byte[] NewFileKey() => RandomNumberGenerator.GetBytes(KeySize);

    public Stream Encrypt(Stream plain, byte[] fileKey)
    {
        ArgumentNullException.ThrowIfNull(plain);
        return new EncryptStream(plain, fileKey);
    }

    public Stream Decrypt(Stream cipher, byte[] fileKey)
    {
        ArgumentNullException.ThrowIfNull(cipher);
        return new DecryptStream(cipher, fileKey);
    }

    private static byte[] Header(byte[] noncePrefix)
    {
        var header = new byte[HeaderSize];
        Magic.CopyTo(header, 0);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), ChunkSize);
        noncePrefix.CopyTo(header, 8);
        return header;
    }

    private static void FillNonce(Span<byte> nonce, ReadOnlySpan<byte> prefix, uint counter)
    {
        prefix.CopyTo(nonce);
        BinaryPrimitives.WriteUInt32BigEndian(nonce[8..], counter);
    }

    private static byte[] Aad(byte[] header, bool final)
    {
        var aad = new byte[HeaderSize + 1];
        header.CopyTo(aad, 0);
        aad[HeaderSize] = final ? (byte)1 : (byte)0;
        return aad;
    }

    private static async Task<int> ReadFullAsync(Stream source, byte[] buffer, int wanted, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < wanted)
        {
            var n = await source.ReadAsync(buffer.AsMemory(total, wanted - total), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                break;
            }

            total += n;
        }

        return total;
    }

    /// <summary>Strumień szyfrogramu czytany z jawnego źródła; wyprzedza o jedną porcję, by wiedzieć, która jest ostatnia.</summary>
    private sealed class EncryptStream : ReadOnlyPullStream
    {
        private readonly Stream _source;
        private readonly AesGcm _aes;
        private readonly byte[] _header;
        private readonly byte[] _prefix;
        private byte[] _current = new byte[ChunkSize];
        private byte[] _next = new byte[ChunkSize];
        private int _currentLength;
        private bool _started;
        private bool _finished;
        private uint _counter;

        public EncryptStream(Stream source, byte[] key)
        {
            _source = source;
            _aes = new AesGcm(key, TagSize);
            _prefix = RandomNumberGenerator.GetBytes(NonceSize - sizeof(uint));
            _header = Header(_prefix);
            SetPending(_header);
        }

        protected override async Task<bool> FillAsync(CancellationToken cancellationToken)
        {
            if (_finished)
            {
                return false;
            }

            if (!_started)
            {
                _started = true;
                _currentLength = await ReadFullAsync(_source, _current, ChunkSize, cancellationToken).ConfigureAwait(false);
            }

            var nextLength = _currentLength == ChunkSize ? await ReadFullAsync(_source, _next, ChunkSize, cancellationToken).ConfigureAwait(false) : 0;
            var final = nextLength == 0;
            var output = new byte[_currentLength + TagSize];
            Span<byte> nonce = stackalloc byte[NonceSize];
            FillNonce(nonce, _prefix, _counter++);
            _aes.Encrypt(nonce, _current.AsSpan(0, _currentLength), output.AsSpan(0, _currentLength), output.AsSpan(_currentLength, TagSize), Aad(_header, final));
            SetPending(output);
            if (final)
            {
                _finished = true;
            }
            else
            {
                (_current, _next) = (_next, _current);
                _currentLength = nextLength;
            }

            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _aes.Dispose();
                _source.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Strumień jawnej treści czytany z szyfrogramu (porcja po porcji, z wyprzedzeniem o jedną porcję).</summary>
    private sealed class DecryptStream : ReadOnlyPullStream
    {
        private const int FullChunk = ChunkSize + TagSize;
        private readonly Stream _source;
        private readonly AesGcm _aes;
        private byte[]? _header;
        private byte[] _current = new byte[FullChunk];
        private byte[] _next = new byte[FullChunk];
        private int _currentLength;
        private bool _started;
        private bool _finished;
        private uint _counter;

        public DecryptStream(Stream source, byte[] key)
        {
            _source = source;
            _aes = new AesGcm(key, TagSize);
        }

        protected override async Task<bool> FillAsync(CancellationToken cancellationToken)
        {
            if (_finished)
            {
                return false;
            }

            if (!_started)
            {
                _started = true;
                var header = new byte[HeaderSize];
                if (await ReadFullAsync(_source, header, HeaderSize, cancellationToken).ConfigureAwait(false) != HeaderSize
                    || !header.AsSpan(0, 4).SequenceEqual(Magic) || BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4)) != ChunkSize)
                {
                    throw new CryptographicException("Niepoprawny nagłówek zaszyfrowanego pliku.");
                }

                _header = header;
                _currentLength = await ReadFullAsync(_source, _current, FullChunk, cancellationToken).ConfigureAwait(false);
            }

            if (_currentLength < TagSize)
            {
                throw new CryptographicException("Zaszyfrowany plik jest obcięty.");
            }

            var nextLength = _currentLength == FullChunk ? await ReadFullAsync(_source, _next, FullChunk, cancellationToken).ConfigureAwait(false) : 0;
            var final = nextLength == 0;
            var plainLength = _currentLength - TagSize;
            var output = new byte[plainLength];
            Span<byte> nonce = stackalloc byte[NonceSize];
            FillNonce(nonce, _header.AsSpan(8, NonceSize - sizeof(uint)), _counter++);
            _aes.Decrypt(nonce, _current.AsSpan(0, plainLength), _current.AsSpan(plainLength, TagSize), output, Aad(_header!, final));
            SetPending(output);
            if (final)
            {
                _finished = true;
            }
            else
            {
                (_current, _next) = (_next, _current);
                _currentLength = nextLength;
            }

            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _aes.Dispose();
                _source.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

/// <summary>Bazowy strumień tylko do odczytu zasilany porcjami (<see cref="FillAsync"/> ustawia kolejną porcję przez <see cref="SetPending"/>).</summary>
internal abstract class ReadOnlyPullStream : Stream
{
    private byte[] _pending = [];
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
        while (_offset >= _pending.Length)
        {
            if (!await FillAsync(cancellationToken).ConfigureAwait(false))
            {
                return 0;
            }
        }

        var n = Math.Min(buffer.Length, _pending.Length - _offset);
        _pending.AsMemory(_offset, n).CopyTo(buffer);
        _offset += n;
        return n;
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected abstract Task<bool> FillAsync(CancellationToken cancellationToken);

    protected void SetPending(byte[] data)
    {
        _pending = data;
        _offset = 0;
    }
}
