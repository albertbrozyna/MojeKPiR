using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Zalaczniki;

namespace MojeKpir.Infrastructure.Zalaczniki;

/// <summary>Domyślny skaner: nie skanuje (status „nieprzeskanowany” — UI pokazuje ostrzeżenie). Podmiana: <c>Zalaczniki:Skaner:Typ = clamav</c>.</summary>
internal sealed class NoOpVirusScanner : IVirusScanner
{
    public Task<WynikSkanu> ScanAsync(Stream content, CancellationToken cancellationToken) => Task.FromResult(WynikSkanu.Nieprzeskanowany);
}

/// <summary>
/// Adapter ClamAV (demon <c>clamd</c>, polecenie <c>zINSTREAM</c>): treść wysyłana porcjami [4 B długość BE][dane], zakończona porcją zerową.
/// Odpowiedź <c>stream: OK</c> → czysty, <c>stream: &lt;nazwa&gt; FOUND</c> → zainfekowany; <c>ERROR</c>/brak połączenia → wyjątek (decyzja o odrzuceniu w potoku).
/// </summary>
internal sealed class ClamAvVirusScanner(IOptions<ZalacznikiOptions> options) : IVirusScanner
{
    private const int ChunkSize = 64 * 1024;

    public async Task<WynikSkanu> ScanAsync(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var skaner = options.Value.Skaner;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(skaner.TimeoutSekundy));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(skaner.Host, skaner.Port, timeout.Token).ConfigureAwait(false);
            var network = client.GetStream();
            await network.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token).ConfigureAwait(false);
            var buffer = new byte[ChunkSize];
            var length = new byte[4];
            int n;
            while ((n = await content.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                BinaryPrimitives.WriteInt32BigEndian(length, n);
                await network.WriteAsync(length, timeout.Token).ConfigureAwait(false);
                await network.WriteAsync(buffer.AsMemory(0, n), timeout.Token).ConfigureAwait(false);
            }

            await network.WriteAsync(new byte[4], timeout.Token).ConfigureAwait(false);
            await network.FlushAsync(timeout.Token).ConfigureAwait(false);
            return Parse(await ReadResponseAsync(network, timeout.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Skaner ClamAV nie odpowiedział w czasie.");
        }
    }

    internal static WynikSkanu Parse(string response)
    {
        var text = response.Trim('\0', '\n', ' ');
        if (text.EndsWith("FOUND", StringComparison.Ordinal))
        {
            return WynikSkanu.Zainfekowany;
        }

        if (text.EndsWith("OK", StringComparison.Ordinal))
        {
            return WynikSkanu.Czysty;
        }

        throw new InvalidOperationException("Skaner ClamAV zwrócił błąd: " + text);
    }

    private static async Task<string> ReadResponseAsync(Stream stream, CancellationToken cancellationToken)
    {
        var bytes = new List<byte>();
        var one = new byte[1];
        while (bytes.Count < 1024 && await stream.ReadAsync(one, cancellationToken).ConfigureAwait(false) == 1)
        {
            if (one[0] == 0)
            {
                break;
            }

            bytes.Add(one[0]);
        }

        return Encoding.UTF8.GetString([.. bytes]);
    }
}
