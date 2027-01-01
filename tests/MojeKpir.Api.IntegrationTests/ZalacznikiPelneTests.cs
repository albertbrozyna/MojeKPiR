#pragma warning disable CA1861 // testy: jednorazowe tablice w treściach żądań
using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Fałszywy demon clamd (zINSTREAM) do testów skanera bez Dockera; odpowiedź zależy od treści i bieżącego stanu.</summary>
internal sealed class FakeClamdServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Task _server;

    public FakeClamdServer(Func<byte[], string> odpowiedz)
    {
        _listener.Start();
        _server = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync();
                }
                catch (Exception ex) when (ex is ObjectDisposedException or SocketException or InvalidOperationException)
                {
                    return;
                }

                using (client)
                {
                    var stream = client.GetStream();
                    await stream.ReadExactlyAsync(new byte[10]);
                    using var tresc = new MemoryStream();
                    var dlugosc = new byte[4];
                    while (true)
                    {
                        await stream.ReadExactlyAsync(dlugosc);
                        var n = BinaryPrimitives.ReadInt32BigEndian(dlugosc);
                        if (n == 0)
                        {
                            break;
                        }

                        var porcja = new byte[n];
                        await stream.ReadExactlyAsync(porcja);
                        tresc.Write(porcja);
                    }

                    await stream.WriteAsync(Encoding.ASCII.GetBytes(odpowiedz(tresc.ToArray()) + "\0"));
                }
            }
        });
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async ValueTask DisposeAsync()
    {
        _listener.Stop();
        await _server;
    }
}

public sealed class ZalacznikiPelneTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/zalaczniki";

    private sealed class KonfigFactory(Dictionary<string, string?> ustawienia) : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(ustawienia));
        }
    }

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, Guid TenantId, Guid Kontrahent)> SetupAsync(ApiFactory? fabryka = null, string kontrahentNazwa = "ACME")
    {
        var f = fabryka ?? factory;
        var api = new AuthApi(f);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(f, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken, tenantId, await ZalacznikiTestData.CreateKontrahentAsync(api, token, kontrahentNazwa));
    }

    private static string Dzien(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private static async Task<string> KodAsync(HttpResponseMessage r) => (await JsonAsync(r)).GetProperty("code").GetString()!;

    private static async Task<IReadOnlyList<Guid>> IdyAsync(AuthApi api, string query, string token) =>
        [.. (await api.GetJsonAsync($"{Url}?{query}", token)).GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetGuid())];

    [Fact]
    public async Task Authz_nowe_endpointy_brak_tokena_zla_rola_i_obcy_tenant()
    {
        var (api, owner, viewer, other, _, kontrahent) = await SetupAsync();
        var id = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf())).GetProperty("id").GetGuid();
        var tagi = new { tagi = new[] { "a" }, opis = "x" };

        // Brak tokena.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje/1/tresc", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", string.Empty, tagi)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/skanuj", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/retencja/kandydaci", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);

        // Viewer: czyta, ale nie taguje, nie skanuje i nie widzi kandydatów do usunięcia.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje/1/tresc", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", viewer, tagi)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/skanuj", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/retencja/kandydaci", viewer)).ShouldBe(HttpStatusCode.Forbidden);

        // Obcy tenant: zasób nie istnieje (404), lista pusta.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje/1/tresc", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", other, tagi)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/skanuj", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync($"{Url}/retencja/kandydaci", other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await IdyAsync(api, "q=faktura", other)).ShouldBeEmpty();
        (await IdyAsync(api, $"dokumentId={kontrahent}", other)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Walidacja_tagow_opisu_i_filtrow()
    {
        var (api, owner, _, _, _, kontrahent) = await SetupAsync();
        var id = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf())).GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", owner, new { tagi = new[] { "ok", "   " } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", owner, new { tagi = new[] { new string('x', 41) } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", owner, new { tagi = Enumerable.Range(0, 21).Select(i => "t" + i).ToArray() })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", owner, new { tagi = Array.Empty<string>(), opis = new string('o', 1001) })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/tagi", owner, new { opis = "bez tagów" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{Guid.CreateVersion7()}/tagi", owner, new { tagi = new[] { "a" } })).ShouldBe(HttpStatusCode.NotFound);

        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?tag={new string('x', 41)}", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?q=a", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?wlascicielTyp=kontrahent&wlascicielId={kontrahent}&dokumentId={kontrahent}", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje/9/tresc", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/skanuj?wersja=9", owner)).ShouldBe(HttpStatusCode.NotFound);

        // Nieudane zmiany nie zostawiają śladu.
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("tagi").GetArrayLength().ShouldBe(0);

        // Usuniętemu załącznikowi nie można zmienić tagów.
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        using var odmowa = await api.SendAsync(HttpMethod.Put, $"{Url}/{id}/tagi", new { tagi = new[] { "a" } }, owner);
        odmowa.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await KodAsync(odmowa)).ShouldBe("zalaczniki.usuniety");
    }

    [Fact]
    public async Task Tagi_i_wyszukiwanie_pelnotekstowe_z_polskimi_znakami_kontrahentem_i_dokumentem()
    {
        var (api, owner, viewer, other, _, kontrahent) = await SetupAsync(kontrahentNazwa: "Kowalski Żółć Sp. z o.o.");
        var drugi = await ZalacznikiTestData.CreateKontrahentAsync(api, owner, "Nowak", "5252248481");
        var a = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf(900, 1), "Umowa najmu.pdf")).GetProperty("id").GetGuid();
        var b = (await ZalacznikiTestData.UploadAsync(api, owner, drugi, ZalacznikiTestData.Pdf(900, 2), "Skan łódzki.pdf")).GetProperty("id").GetGuid();

        using var put = await api.SendAsync(HttpMethod.Put, $"{Url}/{a}/tagi", new { tagi = new[] { "  Umowa ", "PILNE", "umowa" }, opis = "Zażółć gęślą jaźń" }, owner);
        put.StatusCode.ShouldBe(HttpStatusCode.OK, await put.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var zmieniony = await JsonAsync(put);
        zmieniony.GetProperty("tagi").EnumerateArray().Select(t => t.GetString()).ShouldBe(["pilne", "umowa"]);
        zmieniony.GetProperty("opis").GetString().ShouldBe("Zażółć gęślą jaźń");
        (await api.GetJsonAsync($"{Url}/{a}", viewer)).GetProperty("tagi").GetArrayLength().ShouldBe(2);

        (await IdyAsync(api, "tag=UMOWA", owner)).ShouldBe([a]);
        (await IdyAsync(api, "tag=pilne", viewer)).ShouldBe([a]);
        (await IdyAsync(api, "tag=nieznany", owner)).ShouldBeEmpty();

        // Nazwa pliku, opis (bez polskich znaków w zapytaniu i odwrotnie), tag, fragment słowa, kontrahent (nazwa i NIP).
        (await IdyAsync(api, "q=najmu", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=zazolc", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=GĘŚLĄ", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=jazn", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=pil", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=lodzki", owner)).ShouldBe([b]);
        (await IdyAsync(api, "q=kowalski", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=5260250274", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=umowa%20pilne", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=umowa%20lodzki", owner)).ShouldBeEmpty();
        (await IdyAsync(api, "q=brak%20takiego", owner)).ShouldBeEmpty();
        (await IdyAsync(api, "q=%27%3B%20DROP%20TABLE%20zalaczniki%3B--", owner)).ShouldBeEmpty();
        (await IdyAsync(api, "q=%25%25", owner)).ShouldBeEmpty();
        (await IdyAsync(api, "q=umowa&tag=pilne", owner)).ShouldBe([a]);
        (await IdyAsync(api, "q=umowa&tag=inny", owner)).ShouldBeEmpty();

        // Powiązany dokument/właściciel.
        (await IdyAsync(api, $"dokumentId={kontrahent}", owner)).ShouldBe([a]);
        (await IdyAsync(api, $"dokumentId={drugi}&q=lodzki", owner)).ShouldBe([b]);

        // Izolacja: obcy tenant nie znajdzie niczego tymi samymi frazami.
        (await IdyAsync(api, "q=umowa", other)).ShouldBeEmpty();
        (await IdyAsync(api, "tag=pilne", other)).ShouldBeEmpty();

        // Zdjęcie tagów i opisu czyści wyniki, a ponowne ustawienie zostawia zestaw bez zmian.
        using var czyszczenie = await api.SendAsync(HttpMethod.Put, $"{Url}/{a}/tagi", new { tagi = Array.Empty<string>() }, owner);
        czyszczenie.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await IdyAsync(api, "tag=pilne", owner)).ShouldBeEmpty();
        (await IdyAsync(api, "q=zazolc", owner)).ShouldBeEmpty();
        (await IdyAsync(api, "q=najmu", owner)).ShouldBe([a]);

        // Zmiana jest audytowana.
        var audyt = await api.GetJsonAsync($"/api/v1/audyt?typZasobu=zalacznik&idZasobu={a}", owner);
        audyt.GetProperty("items").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Historia_wersji_i_tresc_konkretnej_wersji_z_weryfikacja_hasha()
    {
        var (api, owner, viewer, _, _, kontrahent) = await SetupAsync();
        var v1 = ZalacznikiTestData.Pdf(3000, 1);
        var v2 = ZalacznikiTestData.Pdf(4500, 2);
        var id = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, v1, "umowa-v1.pdf")).GetProperty("id").GetGuid();

        using var form = ZalacznikiTestData.Form(null, null, v2, "umowa-v2.pdf");
        using var nowa = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/{id}/wersje", form, owner);
        nowa.StatusCode.ShouldBe(HttpStatusCode.Created);

        var historia = (await api.GetJsonAsync($"{Url}/{id}/wersje", viewer)).EnumerateArray().ToList();
        historia.Select(w => w.GetProperty("numer").GetInt32()).ShouldBe([2, 1]);
        historia[0].GetProperty("sha256").GetString().ShouldBe(ZalacznikiTestData.Sha(v2));
        historia[1].GetProperty("sha256").GetString().ShouldBe(ZalacznikiTestData.Sha(v1));
        historia[1].GetProperty("wKwarantannie").GetBoolean().ShouldBeFalse();
        JsonSerializer.Serialize(historia).ShouldNotContain("kluczObiektu");

        foreach (var (numer, oczekiwane) in new[] { (1, v1), (2, v2) })
        {
            using var pobranie = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/wersje/{numer}/tresc", null, viewer);
            pobranie.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await pobranie.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(oczekiwane);
            pobranie.Headers.GetValues("X-Content-SHA256").Single().ShouldBe(ZalacznikiTestData.Sha(oczekiwane));
            pobranie.Headers.GetValues("X-Content-Type-Options").Single().ShouldBe("nosniff");
        }

        // Nowa wersja nie usuwa poprzedniej; bieżąca to ostatnia.
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("aktualnaWersja").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Retencja_kandydaci_do_usuniecia_i_usuniecie_tylko_przez_wlasciciela_po_jej_uplywie()
    {
        // Czas testowy jest przesuwany o dobę, więc tokeny wystawione przed przesunięciem wygasają — logowanie powtarzamy po nim.
        var api = new AuthApi(factory);
        var ownerEmail = AuthApi.NewEmail();
        var ownerTokens = await api.RegisterAndLoginAsync(ownerEmail);
        var (tenantId, owner) = await api.CreateFirmAsync(ownerTokens.AccessToken);
        var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, owner);
        var id = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf())).GetProperty("id").GetGuid();
        var bez = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf(800, 5), "bez-retencji.pdf")).GetProperty("id").GetGuid();
        var dzis = DateOnly.FromDateTime(factory.TimeProvider.GetUtcNow().UtcDateTime);

        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/retencja", owner, new { retencjaDo = Dzien(dzis) })).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync($"{Url}/retencja/kandydaci", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        using var wTrakcie = await api.SendAsync(HttpMethod.Delete, $"{Url}/{id}", null, owner);
        wTrakcie.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await KodAsync(wTrakcie)).ShouldBe("zalaczniki.retencja");

        var czlonek = await api.AddMemberWithoutPermissionsAsync(factory, owner, tenantId);
        using var rola = await api.PostAsync("/api/v1/role", new { nazwa = "Usuwacz " + Guid.CreateVersion7(), uprawnienia = new[] { "zalaczniki.odczyt", "zalaczniki.usun", "kontrahenci.odczyt", "kontrahenci.edycja" } }, owner);
        rola.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rolaId = (await JsonAsync(rola)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rolaId}", owner)).ShouldBe(HttpStatusCode.NoContent);

        // Po upływie retencji załącznik jest kandydatem (raport), ale sam się nie usuwa.
        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        owner = await api.SwitchAsync((await api.LoginAsync(ownerEmail)).AccessToken, tenantId);
        var kandydaci = (await api.GetJsonAsync($"{Url}/retencja/kandydaci", owner)).GetProperty("items").EnumerateArray().ToList();
        kandydaci.Select(k => k.GetProperty("id").GetGuid()).ShouldBe([id]);
        kandydaci[0].GetProperty("retencjaDo").GetString().ShouldBe(Dzien(dzis));
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("usuniety").GetBoolean().ShouldBeFalse();

        // Job retencji tylko raportuje (nic nie usuwa) i zostawia ślad w audycie.
        var wynik = await factory.Services.GetRequiredService<RetencjaZalacznikowRaport>().RunOnceAsync(TestContext.Current.CancellationToken);
        wynik.Kandydaci.ShouldBeGreaterThanOrEqualTo(1);
        await factory.Services.GetRequiredService<RetencjaZalacznikowRaport>().RunOnceAsync(TestContext.Current.CancellationToken);
        var powiadomienie = (await api.GetJsonAsync("/api/v1/powiadomienia", owner)).EnumerateArray().Where(p => p.GetProperty("typ").GetString() == "zalaczniki-retencja").ShouldHaveSingleItem();
        powiadomienie.GetProperty("link").GetString().ShouldBe("/zalaczniki/po-retencji");
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("usuniety").GetBoolean().ShouldBeFalse();
        (await api.GetJsonAsync("/api/v1/audyt?akcja=zalaczniki.retencja-kandydaci", owner)).GetProperty("items").GetArrayLength().ShouldBeGreaterThan(0);

        // Członek z uprawnieniem do usuwania (ale nie właściciel) nie usunie załącznika po retencji; załącznik bez retencji — tak.
        var czlonekToken = await api.SwitchAsync((await api.LoginAsync(czlonek.Email)).AccessToken, tenantId);
        (await api.GetJsonAsync($"{Url}/retencja/kandydaci", czlonekToken)).GetProperty("items").GetArrayLength().ShouldBe(1);
        using var odmowa = await api.SendAsync(HttpMethod.Delete, $"{Url}/{id}", null, czlonekToken);
        odmowa.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await KodAsync(odmowa)).ShouldBe("zalaczniki.brak_uprawnienia");
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{bez}", czlonekToken)).ShouldBe(HttpStatusCode.NoContent);

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.GetJsonAsync($"{Url}/retencja/kandydaci", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Skan_ponowny_przenosi_zainfekowana_wersje_do_kwarantanny_a_tresc_nie_jest_serwowana()
    {
        var zainfekowane = false;
        await using var clamd = new FakeClamdServer(_ => zainfekowane ? "stream: Eicar-Test-Signature FOUND" : "stream: OK");
        await using var clam = new KonfigFactory(new Dictionary<string, string?>
        {
            ["Zalaczniki:Skaner:Typ"] = "clamav",
            ["Zalaczniki:Skaner:Host"] = "127.0.0.1",
            ["Zalaczniki:Skaner:Port"] = clamd.Port.ToString(CultureInfo.InvariantCulture),
            ["Zalaczniki:Skaner:TimeoutSekundy"] = "5",
        });
        await clam.InitializeAsync();
        var (api, owner, viewer, other, _, kontrahent) = await SetupAsync(clam);
        var v1 = ZalacznikiTestData.Pdf(1500, 1);
        var utworzony = await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, v1);
        var id = utworzony.GetProperty("id").GetGuid();
        utworzony.GetProperty("statusSkanu").GetString().ShouldBe("Czysty");

        // Skan czystej treści potwierdza status i ustawia czas skanu.
        var czysty = await JsonAsync(await api.SendAsync(HttpMethod.Post, $"{Url}/{id}/skanuj", null, owner));
        czysty.GetProperty("statusSkanu").GetString().ShouldBe("Czysty");
        czysty.GetProperty("wersje")[0].GetProperty("skanowanoO").ValueKind.ShouldBe(JsonValueKind.String);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc", viewer)).ShouldBe(HttpStatusCode.OK);

        // Nowa sygnatura wykrywa zagrożenie → kwarantanna: treść bieżącej i wskazanej wersji nie jest serwowana (nawet właścicielowi).
        zainfekowane = true;
        var skan = await JsonAsync(await api.SendAsync(HttpMethod.Post, $"{Url}/{id}/skanuj", null, owner));
        skan.GetProperty("statusSkanu").GetString().ShouldBe("Zainfekowany");
        skan.GetProperty("wersje")[0].GetProperty("wKwarantannie").GetBoolean().ShouldBeTrue();
        foreach (var token in new[] { owner, viewer })
        {
            using var tresc = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/tresc", null, token);
            tresc.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await KodAsync(tresc)).ShouldBe("zalaczniki.kwarantanna");
            using var wersja = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/wersje/1/tresc", null, token);
            wersja.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        // Ta sama treść wgrana jako inny załącznik (deduplikacja w tenancie) też trafia do kwarantanny przy skanie pierwszego.
        zainfekowane = false;
        var bliznak = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, v1, "kopia.pdf")).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{bliznak}/tresc", owner)).ShouldBe(HttpStatusCode.OK);
        zainfekowane = true;
        (await JsonAsync(await api.SendAsync(HttpMethod.Post, $"{Url}/{bliznak}/skanuj", null, owner))).GetProperty("statusSkanu").GetString().ShouldBe("Zainfekowany");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Nowa wersja (inna treść), gdy skaner uznaje ją za czystą, jest serwowana; stara zostaje w kwarantannie.
        zainfekowane = false;
        using var form = ZalacznikiTestData.Form(null, null, ZalacznikiTestData.Pdf(1800, 9), "poprawiona.pdf");
        using var dodana = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/{id}/wersje", form, owner);
        dodana.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc", owner)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/wersje/1/tresc", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Filtr kwarantanny widzi też plik, którego tylko starsza wersja jest zainfekowana.
        (await IdyAsync(api, "kwarantanna=true", owner)).ShouldBe([id, bliznak], ignoreOrder: true);

        // Obcy tenant nie skanuje cudzych załączników.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/skanuj", other)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Skan_ponowny_przy_niedostepnym_skanerze_nie_zmienia_statusu()
    {
        await using var clam = new KonfigFactory(new Dictionary<string, string?> { ["Zalaczniki:Skaner:Typ"] = "none" });
        await clam.InitializeAsync();
        var (api, owner, _, _, _, kontrahent) = await SetupAsync(clam);
        var id = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf())).GetProperty("id").GetGuid();

        // Skaner „none” zwraca „nieprzeskanowany” — status i czas skanu bez zmian, treść nadal serwowana.
        var wynik = await JsonAsync(await api.SendAsync(HttpMethod.Post, $"{Url}/{id}/skanuj", null, owner));
        wynik.GetProperty("statusSkanu").GetString().ShouldBe("Nieprzeskanowany");
        wynik.GetProperty("wersje")[0].GetProperty("skanowanoO").ValueKind.ShouldBe(JsonValueKind.Null);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc", owner)).ShouldBe(HttpStatusCode.OK);

        var port = new TcpListener(IPAddress.Loopback, 0);
        port.Start();
        var wolny = ((IPEndPoint)port.LocalEndpoint).Port;
        port.Stop();
        await using var martwy = new KonfigFactory(new Dictionary<string, string?>
        {
            ["Zalaczniki:Skaner:Typ"] = "clamav",
            ["Zalaczniki:Skaner:Host"] = "127.0.0.1",
            ["Zalaczniki:Skaner:Port"] = wolny.ToString(CultureInfo.InvariantCulture),
            ["Zalaczniki:Skaner:TimeoutSekundy"] = "2",
            ["Zalaczniki:Skaner:OdrzucajGdyNiedostepny"] = "false",
        });
        await martwy.InitializeAsync();
        var (api2, owner2, _, _, _, kontrahent2) = await SetupAsync(martwy);
        var id2 = (await ZalacznikiTestData.UploadAsync(api2, owner2, kontrahent2, ZalacznikiTestData.Pdf())).GetProperty("id").GetGuid();
        using var odmowa = await api2.SendAsync(HttpMethod.Post, $"{Url}/{id2}/skanuj", null, owner2);
        odmowa.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await KodAsync(odmowa)).ShouldBe("zalaczniki.skaner_niedostepny");
        (await api2.GetJsonAsync($"{Url}/{id2}", owner2)).GetProperty("statusSkanu").GetString().ShouldBe("Nieprzeskanowany");
    }

    [Fact]
    public async Task Polityka_retencji_z_konfiguracji_liczy_koniec_od_konca_roku_wyciagu()
    {
        await using var polityka = new KonfigFactory(new Dictionary<string, string?> { ["Zalaczniki:Retencja:Lata"] = "5" });
        await polityka.InitializeAsync();
        var (api, owner, _, _, tenantId, _) = await SetupAsync(polityka);
        using var rachunek = await api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874", nazwaBanku = "Bank testowy" }, owner);
        rachunek.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rachunekId = (await JsonAsync(rachunek)).GetProperty("id").GetGuid();

        const string mt940 = ":20:STMT\n:25:PL61109010140000071219812874\n:60F:C261201PLN1000,00\n:61:261203D100,50NTRFREF1\n:86:020?00PRZELEW?20Faktura 1?32ACME\n:62F:C261204PLN899,50\n-";
        using var form = new MultipartFormDataContent("b-" + Guid.CreateVersion7().ToString("N"))
        {
            { new StringContent(rachunekId.ToString()), "rachunekId" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes(mt940)), "plik", "wyciag.sta" },
        };
        using var import = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/wyciagi", form, owner);
        import.StatusCode.ShouldBe(HttpStatusCode.Created, await import.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var zalacznikId = (await JsonAsync(import)).GetProperty("import").GetProperty("zalacznikId").GetGuid();

        var zalacznik = await api.GetJsonAsync($"{Url}/{zalacznikId}", owner);
        zalacznik.GetProperty("retencjaDo").GetString().ShouldBe("2031-12-31");
        using var odmowa = await api.SendAsync(HttpMethod.Delete, $"{Url}/{zalacznikId}", null, owner);
        odmowa.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await KodAsync(odmowa)).ShouldBe("zalaczniki.retencja");
        tenantId.ShouldNotBe(Guid.Empty);

        // Przy braku skonfigurowanej polityki (domyślnie) retencja nie jest zgadywana.
        var (api0, owner0, _, _, _, kontrahent0) = await SetupAsync();
        var bez = await ZalacznikiTestData.UploadAsync(api0, owner0, kontrahent0, ZalacznikiTestData.Pdf());
        bez.GetProperty("retencjaDo").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
