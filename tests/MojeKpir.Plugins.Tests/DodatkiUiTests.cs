using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dodatki;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Testing;

namespace MojeKpir.Plugins.Tests;

/// <summary>
/// Dodatek z UI (ADR-069) jako osobne DLL: ekrany z deklaracji w rejestrze i menu (z filtrem uprawnień), metadane z układem, magazyn danych
/// z izolacją firm, authz i audytem, lista dodatków dla administratora instancji.
/// </summary>
public sealed class DodatkiUiTests
{
    private const string AdminEmail = "dodatki-admin@example.test";

    [Fact]
    public async Task Ekrany_dodatku_sa_w_rejestrze_menu_i_ukladach_z_filtrem_uprawnien()
    {
        using var host = new DodatekTestHost();
        await using var factory = await host.StartAsync();
        var api = new AuthApi(factory);

        var rejestr = factory.Services.GetRequiredService<DodatkiRejestr>();
        rejestr.Odrzucone.ShouldBeEmpty();
        rejestr.Ekrany.Select(e => e.ZasobUkladu).ShouldBe(["dodatek.mojekpir.notatki.formularz", "dodatek.mojekpir.notatki.lista"]);
        using (var scope = factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<UkladZasoby>().Find("dodatek.mojekpir.notatki.lista").ShouldNotBeNull().Rodzaj.ShouldBe(RodzajeUkladu.Lista);
        }

        (await factory.CreateClient().GetAsync(new Uri("/api/v1/dodatki/ekrany", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);
        var ekrany = (await api.GetJsonAsync("/api/v1/dodatki/ekrany", ownerToken)).EnumerateArray().ToList();
        ekrany.Count.ShouldBe(2);
        var lista = ekrany.Single(e => e.GetProperty("ekran").GetString() == "lista");
        lista.GetProperty("tytul").GetString().ShouldBe("Notatki");
        lista.GetProperty("daneUrl").GetString().ShouldBe("/api/v1/notatki");
        lista.GetProperty("sciezka").GetString().ShouldBe("/dodatki/mojekpir.notatki/lista");
        lista.GetProperty("ekranFormularza").GetString().ShouldBe("formularz");

        // Menu: pozycja z przetłumaczoną etykietą (katalog dodatku), w języku żądania.
        var menu = (await api.GetJsonAsync("/api/v1/me/nawigacja", ownerToken)).GetProperty("items").EnumerateArray().ToList();
        menu.ShouldContain(i => i.GetProperty("sciezka").GetString() == "/dodatki/mojekpir.notatki/lista" && i.GetProperty("etykieta").GetString() == "Notatki");

        // Metadane listy i formularza (etykiety przetłumaczone, edycja wg uprawnienia zapisu).
        var metaListy = await api.GetJsonAsync("/api/v1/dodatki/ekrany/mojekpir.notatki/lista/metadane-listy", ownerToken);
        metaListy.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("label").GetString()).ShouldContain("Tytuł");
        var metaFormularza = await api.GetJsonAsync("/api/v1/dodatki/ekrany/mojekpir.notatki/formularz/metadane-formularza", ownerToken);
        var tytul = metaFormularza.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "tytul");
        tytul.GetProperty("editable").GetBoolean().ShouldBeTrue();
        tytul.GetProperty("required").GetBoolean().ShouldBeTrue();
        metaFormularza.GetProperty("ekran").GetProperty("mozeZapisywac").GetBoolean().ShouldBeTrue();

        // Rodzaj ekranu niezgodny z endpointem albo nieznany ekran → 404.
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany/mojekpir.notatki/lista/metadane-formularza", ownerToken)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany/obcy/lista/metadane-listy", ownerToken)).ShouldBe(HttpStatusCode.NotFound);

        // Widz: widzi ekrany, ale formularz jest tylko do odczytu.
        var viewer = await api.AddMemberAsync(factory, ownerToken, tenantId, "Viewer");
        var metaWidza = await api.GetJsonAsync("/api/v1/dodatki/ekrany/mojekpir.notatki/formularz/metadane-formularza", viewer.AccessToken);
        metaWidza.GetProperty("pola").EnumerateArray().ShouldAllBe(p => !p.GetProperty("editable").GetBoolean());
        metaWidza.GetProperty("ekran").GetProperty("mozeZapisywac").GetBoolean().ShouldBeFalse();

        // Członek bez uprawnień: brak dostępu do rejestru i metadanych, brak pozycji w menu.
        var none = await api.AddMemberWithoutPermissionsAsync(factory, ownerToken, tenantId);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany", none.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki/ekrany/mojekpir.notatki/lista/metadane-listy", none.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.GetJsonAsync("/api/v1/me/nawigacja", none.AccessToken)).GetProperty("items").EnumerateArray()
            .ShouldNotContain(i => i.GetProperty("sciezka").GetString()!.StartsWith("/dodatki/", StringComparison.Ordinal));

        // Edytor układu działa dla ekranu dodatku (zasób dodatku w katalogu układów, zapis układu firmy).
        var zasoby = (await api.GetJsonAsync("/api/v1/uklady/zasoby", ownerToken)).EnumerateArray().Select(z => z.GetProperty("klucz").GetString()).ToList();
        zasoby.ShouldContain("dodatek.mojekpir.notatki.formularz");
        using var uklad = await api.PostAsync("/api/v1/uklady", new
        {
            zasob = "dodatek.mojekpir.notatki.formularz", zakres = "firma", nazwa = "Mój układ", aktywuj = true,
            uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "tresc", etykieta = "Opis" } } },
        }, ownerToken);
        uklad.StatusCode.ShouldBe(HttpStatusCode.Created, await uklad.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        (await api.GetJsonAsync("/api/v1/dodatki/ekrany/mojekpir.notatki/formularz/metadane-formularza", ownerToken))
            .GetProperty("uklad").GetProperty("uklad").GetProperty("pola")[0].GetProperty("etykieta").GetString().ShouldBe("Opis");
    }

    [Fact]
    public async Task Dane_dodatku_podlegaja_authz_walidacji_izolacji_firm_i_audytowi()
    {
        using var host = new DodatekTestHost();
        await using var factory = await host.StartAsync();
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);

        (await factory.CreateClient().GetAsync(new Uri("/api/v1/notatki", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/notatki", token, new { tytul = "" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/notatki", token, new { tytul = "x", priorytet = "pilny" })).ShouldBe(HttpStatusCode.BadRequest);

        using var created = await api.PostAsync("/api/v1/notatki", new { tytul = "Zadzwonić do US", priorytet = "wysoki", termin = "2027-01-15", wazna = true }, token);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var notatka = await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var id = notatka.GetProperty("id").GetGuid();
        notatka.GetProperty("wersja").GetInt32().ShouldBe(1);

        var strona = await api.GetJsonAsync("/api/v1/notatki", token);
        strona.GetProperty("items").EnumerateArray().ShouldHaveSingleItem().GetProperty("tytul").GetString().ShouldBe("Zadzwonić do US");

        // Zmiana z wersją; nieaktualna wersja → 409.
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/notatki/{id}", token, new { tytul = "Zadzwonić", priorytet = "normalny", wersja = 1 })).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/notatki/{id}", token, new { tytul = "Stare", priorytet = "normalny", wersja = 1 })).ShouldBe(HttpStatusCode.Conflict);
        (await api.GetJsonAsync($"/api/v1/notatki/{id}", token)).GetProperty("wersja").GetInt32().ShouldBe(2);

        // Zła rola: widz czyta, nie zapisuje.
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/notatki/{id}", viewer.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/notatki/{id}", viewer.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Obca firma: nie widzi ani nie zmienia rekordu (filtr tenanta + RLS w magazynie rdzenia), jej lista jest pusta.
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Obca firma");
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/notatki/{id}", otherToken)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/notatki/{id}", otherToken, new { tytul = "Cudza", priorytet = "niski", wersja = 2 })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/notatki/{id}", otherToken)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync("/api/v1/notatki", otherToken)).GetProperty("items").GetArrayLength().ShouldBe(0);

        // Audyt: zmiany danych dodatku są w dzienniku firmy jak każda komenda.
        var audyt = (await api.GetJsonAsync("/api/v1/audyt?typZasobu=notatka", token)).GetProperty("items").EnumerateArray().ToList();
        audyt.ShouldContain(a => a.GetProperty("action").GetString() == "ZmienNotatke" && a.GetProperty("resourceId").GetString() == id.ToString());

        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/notatki/{id}", token)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/notatki/{id}", token)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Lista_dodatkow_tylko_dla_administratora_instancji()
    {
        using var host = new DodatekTestHost();
        Environment.SetEnvironmentVariable("Identity__BootstrapAdminEmail", AdminEmail);
        try
        {
            await using var factory = await host.StartAsync();
            var api = new AuthApi(factory);
            var admin = await api.RegisterAndLoginAsync(AdminEmail);
            var user = await api.RegisterAndLoginAsync();
            var (_, ownerToken) = await api.CreateFirmAsync(user.AccessToken);

            (await factory.CreateClient().GetAsync(new Uri("/api/v1/dodatki", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/dodatki", ownerToken)).ShouldBe(HttpStatusCode.Forbidden);

            var dto = await api.GetJsonAsync("/api/v1/dodatki", admin.AccessToken);
            dto.GetProperty("wersjaKontraktu").GetString().ShouldBe("1.1");
            var dodatek = dto.GetProperty("dodatki").EnumerateArray().ShouldHaveSingleItem();
            dodatek.GetProperty("id").GetString().ShouldBe("mojekpir.notatki");
            dodatek.GetProperty("katalog").GetString().ShouldBe("notatki");
            dodatek.GetProperty("zaladowany").GetBoolean().ShouldBeTrue();
            dodatek.GetProperty("sha256").GetString().ShouldBe(DodatekTestHost.Sha256Of(host.DllPath));
            dodatek.GetProperty("uprawnienia").EnumerateArray().Select(u => u.GetString()).ShouldBe(["notatki.odczyt", "notatki.edytuj"]);
            dodatek.GetProperty("ekrany").GetArrayLength().ShouldBe(2);
            dto.ToString().ShouldNotContain(host.Root, Case.Sensitive, "ścieżka serwera nie wycieka");
        }
        finally
        {
            Environment.SetEnvironmentVariable("Identity__BootstrapAdminEmail", null);
        }
    }

    [Fact]
    public async Task Dodatek_spoza_allow_listy_nie_ma_ekranow_a_admin_widzi_powod()
    {
        using var host = new DodatekTestHost();
        Environment.SetEnvironmentVariable("Identity__BootstrapAdminEmail", AdminEmail);
        try
        {
            await using var factory = await host.StartAsync(allowed: "inny.dodatek");
            var api = new AuthApi(factory);
            factory.Services.GetRequiredService<DodatkiRejestr>().Ekrany.ShouldBeEmpty();
            var owner = await api.RegisterAndLoginAsync();
            var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
            (await api.GetJsonAsync("/api/v1/dodatki/ekrany", token)).GetArrayLength().ShouldBe(0);

            var admin = await api.RegisterAndLoginAsync(AdminEmail);
            var dodatek = (await api.GetJsonAsync("/api/v1/dodatki", admin.AccessToken)).GetProperty("dodatki").EnumerateArray().ShouldHaveSingleItem();
            dodatek.GetProperty("zaladowany").GetBoolean().ShouldBeFalse();
            dodatek.GetProperty("powodPominiecia").GetString()!.ShouldContain("Plugins:Allowed");
        }
        finally
        {
            Environment.SetEnvironmentVariable("Identity__BootstrapAdminEmail", null);
        }
    }
}

/// <summary>Tymczasowy katalog <c>plugins/</c> z kopią dodatku Notatki (jak <see cref="PluginTestHost"/> dla Hello).</summary>
internal sealed class DodatekTestHost : IDisposable
{
    private static readonly string[] Keys = ["Plugins__Directory", "Plugins__Allowed__0", "Plugins__FailFast"];

    public DodatekTestHost()
    {
        Root = Path.Combine(Path.GetTempPath(), "mojekpir-dodatki-" + Guid.CreateVersion7().ToString("N"));
        var source = Path.Combine(AppContext.BaseDirectory, "plugin-src", "notatki");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(Root, "notatki", Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    public string Root { get; }

    public string DllPath => Path.Combine(Root, "notatki", "MojeKpir.Plugin.Notatki.dll");

    public static string Sha256Of(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

    public async Task<ApiFactory> StartAsync(string allowed = "mojekpir.notatki")
    {
        Environment.SetEnvironmentVariable("Plugins__Directory", Root);
        Environment.SetEnvironmentVariable("Plugins__Allowed__0", allowed);
        Environment.SetEnvironmentVariable("Plugins__FailFast", null);
        var factory = new ApiFactory();
        await factory.InitializeAsync();
        return factory;
    }

    public void Dispose()
    {
        foreach (var key in Keys)
        {
            Environment.SetEnvironmentVariable(key, null);
        }

        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
