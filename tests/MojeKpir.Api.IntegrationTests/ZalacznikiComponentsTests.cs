using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Testy komponentów załączników rozwiązanych z kontenera DI: szyfrowanie porcjami, magazyn plików, detektor typu i adapter ClamAV.</summary>
public sealed class ZalacznikiComponentsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    private T Resolve<T>()
        where T : notnull => factory.Services.GetRequiredService<T>();

    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var ms = new MemoryStream();
        await using (stream)
        {
            await stream.CopyToAsync(ms, TestContext.Current.CancellationToken);
        }

        return ms.ToArray();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(65535)]
    [InlineData(65536)]
    [InlineData(65537)]
    [InlineData(131072)]
    [InlineData(200000)]
    public async Task Szyfr_plikow_odtwarza_tresc_dla_roznych_rozmiarow_i_nie_zdradza_jawnego_tekstu(int rozmiar)
    {
        var cipher = Resolve<IFileCipher>();
        var klucz = cipher.NewFileKey();
        var jawny = RandomNumberGenerator.GetBytes(rozmiar);
        var szyfrogram = await ReadAllAsync(cipher.Encrypt(new MemoryStream(jawny), klucz));

        szyfrogram.Length.ShouldBe(16 + rozmiar + (16 * Math.Max(1, (rozmiar + 65535) / 65536)));
        (await ReadAllAsync(cipher.Decrypt(new MemoryStream(szyfrogram), klucz))).ShouldBe(jawny);
        Should.Throw<System.Security.Cryptography.CryptographicException>(async () => await ReadAllAsync(cipher.Decrypt(new MemoryStream(szyfrogram), cipher.NewFileKey())));
    }

    [Fact]
    public async Task Szyfr_plikow_wykrywa_zmiane_obciecie_i_zamiane_kolejnosci_porcji()
    {
        var cipher = Resolve<IFileCipher>();
        var klucz = cipher.NewFileKey();
        var jawny = RandomNumberGenerator.GetBytes(65536 * 3);
        var szyfrogram = await ReadAllAsync(cipher.Encrypt(new MemoryStream(jawny), klucz));
        const int porcja = 65536 + 16;

        var zmieniony = (byte[])szyfrogram.Clone();
        zmieniony[16 + 100] ^= 1;
        await Should.ThrowAsync<CryptographicException>(async () => await ReadAllAsync(cipher.Decrypt(new MemoryStream(zmieniony), klucz)));

        // Obcięcie na granicy porcji (ostatnia porcja znika) — flaga „ostatnia” w AAD wykrywa brak.
        var obciety = szyfrogram[..(16 + (2 * porcja))];
        await Should.ThrowAsync<CryptographicException>(async () => await ReadAllAsync(cipher.Decrypt(new MemoryStream(obciety), klucz)));

        var zamieniony = (byte[])szyfrogram.Clone();
        Array.Copy(szyfrogram, 16, zamieniony, 16 + porcja, porcja);
        Array.Copy(szyfrogram, 16 + porcja, zamieniony, 16, porcja);
        await Should.ThrowAsync<CryptographicException>(async () => await ReadAllAsync(cipher.Decrypt(new MemoryStream(zamieniony), klucz)));

        await Should.ThrowAsync<CryptographicException>(async () => await ReadAllAsync(cipher.Decrypt(new MemoryStream("niepoprawny naglowek, wcale nie MKZ1"u8.ToArray()), klucz)));
    }

    [Fact]
    public async Task Magazyn_plikow_zapisuje_odczytuje_usuwa_idempotentnie_i_odrzuca_klucze_z_path_traversal()
    {
        var storage = Resolve<IFileStorage>();
        var klucz = new StorageKey(Tenant, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)));
        (await storage.ExistsAsync(klucz, TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await storage.OpenReadAsync(klucz, TestContext.Current.CancellationToken)).ShouldBeNull();

        await storage.PutAsync(klucz, new MemoryStream([1, 2, 3]), TestContext.Current.CancellationToken);
        await storage.PutAsync(klucz, new MemoryStream([9, 9, 9]), TestContext.Current.CancellationToken);
        (await ReadAllAsync((await storage.OpenReadAsync(klucz, TestContext.Current.CancellationToken))!)).ShouldBe([1, 2, 3]);

        await storage.DeleteAsync(klucz, TestContext.Current.CancellationToken);
        (await storage.ExistsAsync(klucz, TestContext.Current.CancellationToken)).ShouldBeFalse();
        await storage.DeleteAsync(klucz, TestContext.Current.CancellationToken);

        // Klucz z obcą wartością nie może powstać (path traversal), a pusty tenant jest odrzucany przez magazyn.
        Should.Throw<ArgumentException>(() => new StorageKey(Tenant, "..%2f..%2f" + new string('a', 54)));
        await Should.ThrowAsync<ArgumentException>(async () => await storage.PutAsync(default, new MemoryStream([1]), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Detektor_typu_rozpoznaje_po_sygnaturze_i_ignoruje_reszte()
    {
        var detektor = Resolve<IContentTypeDetector>();
        detektor.Detect("%PDF-1.4 reszta"u8).ShouldBe("application/pdf");
        detektor.Detect([0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10]).ShouldBe("image/jpeg");
        detektor.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]).ShouldBe("image/png");
        detektor.Detect("<?xml version=\"1.0\"?><a/>"u8).ShouldBe("application/xml");
        detektor.Detect([0xEF, 0xBB, 0xBF, .. "<?xml version=\"1.0\"?>"u8]).ShouldBe("application/xml");
        detektor.Detect("Zażółć gęślą jaźń\nkolumna;kolumna\n"u8).ShouldBe("text/plain");
        detektor.Detect("MZ\u0090\0\u0003\0\0\0"u8).ShouldBeNull();
        detektor.Detect("PK\u0003\u0004\u0014\0"u8).ShouldBeNull();
        detektor.Detect([0x7F, 0x45, 0x4C, 0x46, 2, 1, 1]).ShouldBeNull();
        detektor.Detect([0xC3, 0x28, 0x41]).ShouldBeNull();
        detektor.Detect([]).ShouldBeNull();
    }

    private static (TcpListener Listener, Task Server) FakeClamd(Func<byte[], string> reply)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync();
                }
                catch (Exception ex) when (ex is ObjectDisposedException or SocketException or InvalidOperationException)
                {
                    return;
                }

                using (client)
                {
                    var stream = client.GetStream();
                    var command = new byte[10];
                    await stream.ReadExactlyAsync(command);
                    using var content = new MemoryStream();
                    var length = new byte[4];
                    while (true)
                    {
                        await stream.ReadExactlyAsync(length);
                        var n = BinaryPrimitives.ReadInt32BigEndian(length);
                        if (n == 0)
                        {
                            break;
                        }

                        var chunk = new byte[n];
                        await stream.ReadExactlyAsync(chunk);
                        content.Write(chunk);
                    }

                    await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(reply(content.ToArray()) + "\0"));
                }
            }
        });
        return (listener, server);
    }

    /// <summary>Fabryka z włączonym adapterem ClamAV wskazującym na (fałszywy) demon clamd.</summary>
    private sealed class ClamAvFactory(int port, bool odrzucajGdyNiedostepny) : ApiFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Zalaczniki:Skaner:Typ"] = "clamav",
                ["Zalaczniki:Skaner:Host"] = "127.0.0.1",
                ["Zalaczniki:Skaner:Port"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Zalaczniki:Skaner:TimeoutSekundy"] = "5",
                ["Zalaczniki:Skaner:OdrzucajGdyNiedostepny"] = odrzucajGdyNiedostepny ? "true" : "false",
            }));
        }
    }

    [Fact]
    public async Task Adapter_ClamAV_rozpoznaje_czysty_zainfekowany_i_blad_a_potok_odrzuca_wirusa()
    {
        var (listener, server) = FakeClamd(content => System.Text.Encoding.Latin1.GetString(content).Contains("EICAR", StringComparison.Ordinal) ? "stream: Eicar-Signature FOUND" : "stream: OK");
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            await using var clam = new ClamAvFactory(port, true);
            await clam.InitializeAsync();
            var skaner = clam.Services.GetRequiredService<IVirusScanner>();
            (await skaner.ScanAsync(new MemoryStream("czysty plik"u8.ToArray()), TestContext.Current.CancellationToken)).ShouldBe(WynikSkanu.Czysty);
            (await skaner.ScanAsync(new MemoryStream("X5O!P%@AP EICAR"u8.ToArray()), TestContext.Current.CancellationToken)).ShouldBe(WynikSkanu.Zainfekowany);

            var api = new AuthApi(clam);
            var owner = await api.RegisterAndLoginAsync();
            var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
            var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, token);

            var czysty = await ZalacznikiTestData.UploadAsync(api, token, kontrahent, ZalacznikiTestData.Pdf(400, 1));
            czysty.GetProperty("statusSkanu").GetString().ShouldBe("Czysty");

            byte[] wirus = [.. "%PDF-1.4 EICAR"u8, .. new byte[50]];
            using var odrzucony = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/zalaczniki", ZalacznikiTestData.Form("kontrahent", kontrahent, wirus), token);
            odrzucony.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await odrzucony.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("zalaczniki.wirus");
            (await api.GetJsonAsync($"/api/v1/zalaczniki?wlascicielTyp=kontrahent&wlascicielId={kontrahent}", token)).GetProperty("items").GetArrayLength().ShouldBe(1);
        }
        finally
        {
            listener.Stop();
            await server;
        }
    }

    [Fact]
    public async Task Niedostepny_skaner_odrzuca_upload_albo_zapisuje_jako_nieprzeskanowany_wg_konfiguracji()
    {
        var wolny = new TcpListener(IPAddress.Loopback, 0);
        wolny.Start();
        var port = ((IPEndPoint)wolny.LocalEndpoint).Port;
        wolny.Stop();

        foreach (var (odrzucaj, oczekiwany) in new[] { (true, HttpStatusCode.UnprocessableEntity), (false, HttpStatusCode.Created) })
        {
            await using var clam = new ClamAvFactory(port, odrzucaj);
            await clam.InitializeAsync();
            var api = new AuthApi(clam);
            var owner = await api.RegisterAndLoginAsync();
            var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
            var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, token);
            using var response = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/zalaczniki", ZalacznikiTestData.Form("kontrahent", kontrahent, ZalacznikiTestData.Pdf()), token);
            response.StatusCode.ShouldBe(oczekiwany);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
            if (odrzucaj)
            {
                body.GetProperty("code").GetString().ShouldBe("zalaczniki.skaner_niedostepny");
            }
            else
            {
                body.GetProperty("statusSkanu").GetString().ShouldBe("Nieprzeskanowany");
            }
        }
    }
}
