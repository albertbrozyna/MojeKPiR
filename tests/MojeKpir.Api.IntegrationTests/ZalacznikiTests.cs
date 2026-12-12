using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

internal static class ZalacznikiTestData
{
    public static byte[] Pdf(int size = 2048, byte seed = 7)
    {
        var bytes = new byte[size];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 31) + seed);
        }

        "%PDF-1.7\n"u8.CopyTo(bytes);
        return bytes;
    }

    public static MultipartFormDataContent Form(string? typ, Guid? id, byte[]? plik, string nazwa = "faktura.pdf", string deklarowanyTyp = "application/pdf")
    {
        var form = new MultipartFormDataContent("test-boundary-" + Guid.CreateVersion7().ToString("N"));
        if (typ is not null)
        {
            form.Add(new StringContent(typ), "wlascicielTyp");
        }

        if (id is not null)
        {
            form.Add(new StringContent(id.Value.ToString()), "wlascicielId");
        }

        if (plik is not null)
        {
            var content = new ByteArrayContent(plik);
            content.Headers.ContentType = new MediaTypeHeaderValue(deklarowanyTyp);
            form.Add(content, "plik", nazwa);
        }

        return form;
    }

    public static async Task<HttpResponseMessage> SendFormAsync(AuthApi api, HttpMethod method, string path, HttpContent content, string? bearer)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<Guid> CreateKontrahentAsync(AuthApi api, string token, string nazwa = "ACME", string nip = "5260250274")
    {
        using var r = await api.PostAsync("/api/v1/kontrahenci", new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = nip, nazwa, kraj = "PL", dostawca = true, odbiorca = false }, token);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public static async Task<JsonElement> UploadAsync(AuthApi api, string token, Guid kontrahent, byte[] plik, string nazwa = "faktura.pdf", string deklarowanyTyp = "application/pdf")
    {
        using var response = await SendFormAsync(api, HttpMethod.Post, "/api/v1/zalaczniki", Form("kontrahent", kontrahent, plik, nazwa, deklarowanyTyp), token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public static string Sha(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
}

public sealed class ZalacznikiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/zalaczniki";
    private static readonly string[] UprawnieniaZalacznikow = ["zalaczniki.odczyt", "zalaczniki.dodaj", "zalaczniki.usun"];

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, Guid TenantId, Guid Kontrahent)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken, tenantId, await ZalacznikiTestData.CreateKontrahentAsync(api, token));
    }

    private static async Task<HttpStatusCode> PostFormAsync(AuthApi api, string? bearer, HttpContent content, string path = Url)
    {
        using var response = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, path, content, bearer);
        return response.StatusCode;
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_brak_uprawnien_wlasciciela()
    {
        var (api, owner, viewer, _, tenantId, kontrahent) = await SetupAsync();
        var zalacznik = await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf());
        var id = zalacznik.GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Get, Url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await PostFormAsync(api, null, ZalacznikiTestData.Form("kontrahent", kontrahent, ZalacznikiTestData.Pdf()))).ShouldBe(HttpStatusCode.Unauthorized);

        // Viewer czyta, ale nie dodaje, nie usuwa i nie ustawia retencji.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?wlascicielTyp=kontrahent&wlascicielId={kontrahent}", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc", viewer)).ShouldBe(HttpStatusCode.OK);
        (await PostFormAsync(api, viewer, ZalacznikiTestData.Form("kontrahent", kontrahent, ZalacznikiTestData.Pdf()))).ShouldBe(HttpStatusCode.Forbidden);
        (await PostFormAsync(api, viewer, ZalacznikiTestData.Form(null, null, ZalacznikiTestData.Pdf()), $"{Url}/{id}/wersje")).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/przywroc", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/retencja", viewer, new { retencjaDo = "2099-01-01" })).ShouldBe(HttpStatusCode.Forbidden);

        // Członek bez żadnych uprawnień nie widzi niczego.
        var bez = await api.AddMemberWithoutPermissionsAsync(factory, owner, tenantId);
        (await api.StatusOfAsync(HttpMethod.Get, Url, bez.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}", bez.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Uprawnienie do załączników bez uprawnienia do właściciela (kontrahenci.*) nie wystarcza (obrona w głąb).
        var czlonek = await api.AddMemberWithoutPermissionsAsync(factory, owner, tenantId);
        using var rola = await api.PostAsync("/api/v1/role", new { nazwa = "Tylko załączniki " + Guid.CreateVersion7(), uprawnienia = UprawnieniaZalacznikow }, owner);
        rola.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rolaId = (await rola.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rolaId}", owner)).ShouldBe(HttpStatusCode.NoContent);
        using var odmowa = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, Url, ZalacznikiTestData.Form("kontrahent", kontrahent, ZalacznikiTestData.Pdf()), czlonek.AccessToken);
        odmowa.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await odmowa.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("zalaczniki.brak_uprawnienia");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}", czlonek.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, Url, czlonek.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync(Url, czlonek.AccessToken)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Walidacja_rozmiar_typ_po_sygnaturze_i_pola_formularza()
    {
        var (api, owner, _, _, _, kontrahent) = await SetupAsync();
        var pdf = ZalacznikiTestData.Pdf();

        (await PostFormAsync(api, owner, ZalacznikiTestData.Form(null, kontrahent, pdf))).ShouldBe(HttpStatusCode.BadRequest);
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form("kontrahent", null, pdf))).ShouldBe(HttpStatusCode.BadRequest);
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form("kontrahent", kontrahent, null))).ShouldBe(HttpStatusCode.BadRequest);
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form("nieznany", kontrahent, pdf))).ShouldBe(HttpStatusCode.BadRequest);
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form("kontrahent", kontrahent, []))).ShouldBe(HttpStatusCode.BadRequest);
        using var json = await api.PostAsync(Url, new { wlascicielTyp = "kontrahent" }, owner);
        json.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);

        // Właściciel nie istnieje (także obcy tenant) → 404.
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form("kontrahent", Guid.CreateVersion7(), pdf))).ShouldBe(HttpStatusCode.NotFound);

        // Przekroczenie limitu rozmiaru → 413.
        var zaDuzy = ZalacznikiTestData.Pdf((int)ApiFactory.MaksRozmiarZalacznika + 1);
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form("kontrahent", kontrahent, zaDuzy))).ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        var naLimicie = ZalacznikiTestData.Pdf((int)ApiFactory.MaksRozmiarZalacznika, 9);
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form("kontrahent", kontrahent, naLimicie))).ShouldBe(HttpStatusCode.Created);

        // Typ liczy się po sygnaturze, nie po rozszerzeniu ani deklarowanym Content-Type → 415.
        byte[] exe = [.. "MZ"u8, .. new byte[200]];
        byte[] zip = [.. "PK\u0003\u0004"u8, .. new byte[200]];
        byte[] elf = [0x7F, .. "ELF"u8, .. new byte[200]];
        byte[] html = "<html><script>alert(1)</script></html>"u8.ToArray();
        byte[] binarny = [0x00, 0x01, 0x02, 0xFF, 0xFE, 0x10];
        foreach (var (dane, nazwa) in (IEnumerable<(byte[], string)>)[(exe, "faktura.pdf"), (zip, "dowod.png"), (elf, "skan.jpg"), (binarny, "notatka.txt")])
        {
            using var response = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, Url, ZalacznikiTestData.Form("kontrahent", kontrahent, dane, nazwa), owner);
            response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType, nazwa);
            (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("zalaczniki.niedozwolony_typ");
        }

        // HTML jest tekstem (dozwolony text/plain) — serwowany jako attachment z nosniff, więc nie wykona się w przeglądarce.
        var tekst = await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, html, "strona.html", "text/html");
        tekst.GetProperty("typTresci").GetString().ShouldBe("text/plain");
    }

    [Fact]
    public async Task Happy_path_upload_pobranie_wersje_wyszukiwanie_usuniecie_i_retencja()
    {
        var (api, owner, viewer, _, _, kontrahent) = await SetupAsync();
        var v1 = ZalacznikiTestData.Pdf(150_000, 1);
        var v2 = ZalacznikiTestData.Pdf(70_000, 2);

        var utworzony = await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, v1, "Umowa ramowa.pdf", "application/octet-stream");
        var id = utworzony.GetProperty("id").GetGuid();
        utworzony.GetProperty("nazwa").GetString().ShouldBe("Umowa ramowa.pdf");
        utworzony.GetProperty("typTresci").GetString().ShouldBe("application/pdf");
        utworzony.GetProperty("rozmiar").GetInt64().ShouldBe(v1.Length);
        utworzony.GetProperty("sha256").GetString().ShouldBe(ZalacznikiTestData.Sha(v1));
        utworzony.GetProperty("statusSkanu").GetString().ShouldBe("Nieprzeskanowany");
        utworzony.GetProperty("aktualnaWersja").GetInt32().ShouldBe(1);
        utworzony.ToString().ShouldNotContain("kluczObiektu");
        utworzony.ToString().ShouldNotContain("kluczPliku");

        // Pobranie: bajty identyczne, nagłówki bezpieczne.
        using var pobranie = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/tresc", bearer: viewer);
        pobranie.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await pobranie.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(v1);
        pobranie.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        pobranie.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        pobranie.Content.Headers.ContentDisposition.FileName!.ShouldContain("Umowa");
        pobranie.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        pobranie.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("default-src 'none'");
        pobranie.Headers.GetValues("Cache-Control").Single().ShouldContain("no-store");
        pobranie.Headers.GetValues("X-Content-SHA256").Single().ShouldBe(ZalacznikiTestData.Sha(v1));

        // Nowa wersja: numer rośnie, stara wersja pozostaje dostępna.
        using var wersja = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/{id}/wersje", ZalacznikiTestData.Form(null, null, v2, "Umowa ramowa v2.pdf"), owner);
        wersja.StatusCode.ShouldBe(HttpStatusCode.Created);
        var po = await wersja.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        po.GetProperty("aktualnaWersja").GetInt32().ShouldBe(2);
        po.GetProperty("nazwa").GetString().ShouldBe("Umowa ramowa v2.pdf");
        po.GetProperty("wersje").GetArrayLength().ShouldBe(2);
        po.GetProperty("wersje")[0].GetProperty("numer").GetInt32().ShouldBe(2);
        using var biezaca = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/tresc", bearer: owner);
        (await biezaca.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(v2);
        using var stara = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/tresc?wersja=1", bearer: owner);
        (await stara.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(v1);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc?wersja=9", owner)).ShouldBe(HttpStatusCode.NotFound);

        // Lista/wyszukiwanie po właścicielu, frazie i typie.
        var drugi = await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3], "logo.png", "image/png");
        var inny = await ZalacznikiTestData.CreateKontrahentAsync(api, owner, "Beta", "5252344078");
        await ZalacznikiTestData.UploadAsync(api, owner, inny, ZalacznikiTestData.Pdf(500, 3), "inny.pdf");
        var lista = await api.GetJsonAsync($"{Url}?wlascicielTyp=kontrahent&wlascicielId={kontrahent}", viewer);
        lista.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ShouldBe([drugi.GetProperty("id").GetGuid(), id]);
        lista.GetProperty("items")[0].TryGetProperty("wersje", out var wersjeNaLiscie).ShouldBeTrue();
        wersjeNaLiscie.ValueKind.ShouldBe(JsonValueKind.Null);
        (await api.GetJsonAsync($"{Url}?q=UMOWA", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}?typTresci=image/png", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}", owner)).GetProperty("items").GetArrayLength().ShouldBe(3);
        var strona = await api.GetJsonAsync($"{Url}?limit=2", owner);
        strona.GetProperty("items").GetArrayLength().ShouldBe(2);
        var dalej = await api.GetJsonAsync($"{Url}?limit=2&kursor={Uri.EscapeDataString(strona.GetProperty("nextCursor").GetString()!)}", owner);
        dalej.GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?limit=2&kursor=bzdura", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?q=a", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?wlascicielId={kontrahent}", owner)).ShouldBe(HttpStatusCode.BadRequest);

        // Retencja: usunięcie zablokowane, skrócenie niedozwolone, wydłużenie dozwolone.
        var dzis = DateOnly.FromDateTime(factory.TimeProvider.GetUtcNow().UtcDateTime);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/retencja", owner, new { retencjaDo = dzis.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/retencja", owner, new { retencjaDo = dzis.AddDays(30).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) })).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/retencja", owner, new { retencjaDo = dzis.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/retencja", owner, new { retencjaDo = dzis.AddDays(60).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) })).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("retencjaDo").GetString().ShouldBe(dzis.AddDays(60).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        // Usunięcie miękkie: znika z listy, jest w liście usuniętych, nie przyjmuje wersji, da się przywrócić.
        var drugiId = drugi.GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{drugiId}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{drugiId}", owner)).ShouldBe(HttpStatusCode.Conflict);
        (await api.GetJsonAsync($"{Url}?wlascicielTyp=kontrahent&wlascicielId={kontrahent}", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}?wlascicielTyp=kontrahent&wlascicielId={kontrahent}&usuniete=true", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await PostFormAsync(api, owner, ZalacznikiTestData.Form(null, null, v2), $"{Url}/{drugiId}/wersje")).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{drugiId}/przywroc", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{drugiId}/przywroc", owner)).ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Nazwa_pliku_jest_sanityzowana_a_sciezki_magazynu_nie_zalezą_od_uzytkownika()
    {
        var (api, owner, _, _, tenantId, kontrahent) = await SetupAsync();
        var dane = ZalacznikiTestData.Pdf(900, 77);
        var z = await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, dane, "../../../etc/passwd‮.pdf");
        z.GetProperty("nazwa").GetString().ShouldBe("passwd.pdf");

        var sha = ZalacznikiTestData.Sha(dane);
        var oczekiwana = Path.Combine(factory.ZalacznikiDirectory, tenantId.ToString("N"), sha[..2], sha);
        File.Exists(oczekiwana).ShouldBeTrue();
        foreach (var plik in Directory.EnumerateFiles(factory.ZalacznikiDirectory, "*", SearchOption.AllDirectories).Where(p => !p.EndsWith("kek.bin", StringComparison.Ordinal)))
        {
            Path.GetFullPath(plik).ShouldStartWith(Path.GetFullPath(factory.ZalacznikiDirectory));
            Path.GetFileName(plik).ShouldMatch("^[0-9a-f]{64}$");
        }

        // Treść w magazynie jest zaszyfrowana (nagłówek MKZ1, brak jawnych sygnatur).
        var surowe = await File.ReadAllBytesAsync(oczekiwana, TestContext.Current.CancellationToken);
        surowe.AsSpan(0, 4).SequenceEqual("MKZ1"u8).ShouldBeTrue();
        surowe.AsSpan().IndexOf("%PDF-"u8).ShouldBe(-1);
        surowe.Length.ShouldBe(16 + dane.Length + 16);
    }

    [Fact]
    public async Task Manipulacja_w_magazynie_jest_wykrywana_a_ta_sama_tresc_jest_deduplikowana()
    {
        var (api, owner, _, _, tenantId, kontrahent) = await SetupAsync();
        var dane = ZalacznikiTestData.Pdf(130_000, 55);
        var pierwszy = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, dane, "a.pdf")).GetProperty("id").GetGuid();
        var drugi = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, dane, "b.pdf")).GetProperty("id").GetGuid();

        var sha = ZalacznikiTestData.Sha(dane);
        var sciezka = Path.Combine(factory.ZalacznikiDirectory, tenantId.ToString("N"), sha[..2], sha);
        Directory.EnumerateFiles(Path.GetDirectoryName(sciezka)!).Count().ShouldBe(1);
        foreach (var id in new[] { pierwszy, drugi })
        {
            using var ok = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/tresc", bearer: owner);
            (await ok.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(dane);
        }

        var surowe = await File.ReadAllBytesAsync(sciezka, TestContext.Current.CancellationToken);
        surowe[^40] ^= 0xFF;
        await File.WriteAllBytesAsync(sciezka, surowe, TestContext.Current.CancellationToken);
        await Should.ThrowAsync<Exception>(async () =>
        {
            using var zepsute = await api.SendAsync(HttpMethod.Get, $"{Url}/{pierwszy}/tresc", bearer: owner);
            if (zepsute.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException("Serwer odrzucił pobranie: " + zepsute.StatusCode);
            }

            await zepsute.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        });
    }

    [Fact]
    public async Task Rownolegle_uploady_tej_samej_tresci_daja_czytelne_zalaczniki()
    {
        var (api, owner, _, _, _, kontrahent) = await SetupAsync();
        var dane = ZalacznikiTestData.Pdf(90_000, 99);
        var wyniki = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => ZalacznikiTestData.UploadAsync(api, owner, kontrahent, dane, $"rownolegle-{i}.pdf")));
        foreach (var w in wyniki)
        {
            using var pobranie = await api.SendAsync(HttpMethod.Get, $"{Url}/{w.GetProperty("id").GetGuid()}/tresc", bearer: owner);
            (await pobranie.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(dane);
        }
    }

    [Fact]
    public async Task Izolacja_tenantow_obcy_tenant_nie_widzi_i_nie_dodaje_do_cudzego_kontrahenta()
    {
        var (api, owner, _, other, _, kontrahent) = await SetupAsync();
        var id = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, ZalacznikiTestData.Pdf())).GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/tresc", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await PostFormAsync(api, other, ZalacznikiTestData.Form(null, null, ZalacznikiTestData.Pdf()), $"{Url}/{id}/wersje")).ShouldBe(HttpStatusCode.NotFound);
        (await PostFormAsync(api, other, ZalacznikiTestData.Form(null, null, ZalacznikiTestData.Pdf()), $"{Url}/{Guid.CreateVersion7()}/wersje")).ShouldBe(HttpStatusCode.NotFound);
        (await PostFormAsync(api, other, ZalacznikiTestData.Form("kontrahent", kontrahent, ZalacznikiTestData.Pdf()))).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync($"{Url}?wlascicielTyp=kontrahent&wlascicielId={kontrahent}", other)).GetProperty("items").GetArrayLength().ShouldBe(0);

        // Ta sama treść w innym tenancie ma własny obiekt i własny klucz (brak współdzielenia między tenantami).
        var obcy = await ZalacznikiTestData.CreateKontrahentAsync(api, other);
        var dane = ZalacznikiTestData.Pdf(1234, 5);
        var a = (await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, dane)).GetProperty("id").GetGuid();
        var b = (await ZalacznikiTestData.UploadAsync(api, other, obcy, dane)).GetProperty("id").GetGuid();
        using var plik = await api.SendAsync(HttpMethod.Get, $"{Url}/{b}/tresc", bearer: other);
        (await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(dane);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{a}/tresc", other)).ShouldBe(HttpStatusCode.NotFound);
        Directory.GetDirectories(factory.ZalacznikiDirectory).Length.ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Kontrahent_ma_akcje_zalacznikow_zgodne_z_uprawnieniami_i_wpisy_w_katalogu_akcji()
    {
        var (api, owner, viewer, _, _, kontrahent) = await SetupAsync();

        var admin = await api.GetJsonAsync($"/api/v1/kontrahenci/{kontrahent}", owner);
        var akcje = admin.GetProperty("_actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!);
        akcje["zalaczniki"].GetProperty("enabled").GetBoolean().ShouldBeTrue();
        akcje["zalaczniki"].GetProperty("href").GetString()!.ShouldContain($"wlascicielId={kontrahent}");
        akcje["dodaj-zalacznik"].GetProperty("enabled").GetBoolean().ShouldBeTrue();
        akcje["dodaj-zalacznik"].GetProperty("method").GetString().ShouldBe("POST");

        var czytelnik = await api.GetJsonAsync($"/api/v1/kontrahenci/{kontrahent}", viewer);
        var akcjeViewera = czytelnik.GetProperty("_actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!);
        akcjeViewera["zalaczniki"].GetProperty("enabled").GetBoolean().ShouldBeTrue();
        akcjeViewera["dodaj-zalacznik"].GetProperty("enabled").GetBoolean().ShouldBeFalse();

        // Katalog akcji (konfigurowalne przyciski, ADR-047) zna nowe akcje kontrahenta bez edycji jego deskryptora.
        var katalog = await api.GetJsonAsync("/api/v1/akcje/katalog?typZasobu=kontrahent", owner);
        var kody = katalog.EnumerateArray().SelectMany(t => t.GetProperty("akcje").EnumerateArray()).Select(a => a.GetProperty("kod").GetString()).ToList();
        kody.ShouldContain("zalaczniki");
        kody.ShouldContain("dodaj-zalacznik");
        kody.ShouldContain("edytuj");
    }

    [Fact]
    public void Zlozony_potok_ma_domyslnie_skaner_noop_a_wlasciciele_sa_unikalni()
    {
        using var scope = factory.Services.CreateScope();
        var skaner = scope.ServiceProvider.GetRequiredService<IVirusScanner>();
        skaner.GetType().Name.ShouldBe("NoOpVirusScanner");
        scope.ServiceProvider.GetRequiredService<WlascicieleZalacznikow>().Find("KONTRAHENT")!.Typ.ShouldBe("kontrahent");
        Should.Throw<InvalidOperationException>(() => new WlascicieleZalacznikow([new FakeOwner("x"), new FakeOwner("x")]));
        new StorageKey(new TenantId(Guid.CreateVersion7()), new string('a', 64)).Name.Length.ShouldBe(64);
        foreach (var zly in new[] { "../../etc/passwd", "..", new string('A', 64), new string('a', 63), new string('a', 64) + "/", "a/b", string.Empty })
        {
            Should.Throw<ArgumentException>(() => new StorageKey(new TenantId(Guid.CreateVersion7()), zly), zly);
        }
    }

    private sealed class FakeOwner(string typ) : IWlascicielZalacznika
    {
        public string Typ => typ;

        public string Nazwa => typ;

        public string UprawnienieOdczytu => "a.b";

        public string UprawnienieZapisu => "a.c";

        public IReadOnlySet<string> DozwoloneTypyTresci { get; } = new HashSet<string>();

        public Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
