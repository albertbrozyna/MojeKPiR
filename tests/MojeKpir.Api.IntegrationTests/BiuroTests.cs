using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Biuro rachunkowe (ADR-063): przepływ zgody, macierz dostępu, dostęp pochodny, odwołanie, audyt „w imieniu klienta”.</summary>
public sealed class BiuroTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Terminy = "/api/v1/kalendarz/terminy";
    private static readonly int[] Dni1 = [1];
    private static readonly string[] KalOdczyt = ["kalendarz.odczyt"];

    [Fact]
    public async Task Przeplyw_zaproszenia_klienta_macierz_grupa_przelaczenie_i_odczyt()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var group = await w.CreateGroupAsync("Księgowe");
        var op = await w.AddOperatorAsync("Operator", group);
        using (var own = await w.Api.PostAsync(Terminy, BiuroWorld.Termin("Własny termin klienta"), klient.OwnerToken))
        {
            own.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var link = await w.LinkByClientInvitationAsync(klient, klient.AccountantRoleId, klient.ViewerRoleId);
        (await w.SwitchAsync(op, klient.TenantId)).Status.ShouldBe(HttpStatusCode.NotFound); // brak wpisu w macierzy
        await w.SetAccessAsync(klient, ("Grupa", group, klient.ViewerRoleId));

        var (status, token) = await w.SwitchAsync(op, klient.TenantId);
        status.ShouldBe(HttpStatusCode.OK);
        var list = await w.Api.GetJsonAsync(Terminy, token!);
        list.EnumerateArray().Select(e => e.GetProperty("tytul").GetString()).ShouldContain("Własny termin klienta");
        (await w.Api.StatusOfAsync(HttpMethod.Post, Terminy, token!, BiuroWorld.Termin())).ShouldBe(HttpStatusCode.Forbidden); // rola Viewer: tylko odczyt

        // Zmiana roli grupy w macierzy działa od razu na tym samym tokenie.
        await w.SetAccessAsync(klient, ("Grupa", group, klient.AccountantRoleId));
        (await w.Api.StatusOfAsync(HttpMethod.Post, Terminy, token!, BiuroWorld.Termin("Dodany przez biuro"))).ShouldBe(HttpStatusCode.Created);

        // Powiązanie widoczne po obu stronach.
        (await w.Api.GetJsonAsync($"/api/v1/dostep-biura/powiazania", klient.OwnerToken)).EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(link);
        (await w.Api.GetJsonAsync($"{BiuroWorld.Baza}/{w.BiuroId}/powiazania", w.Owner.Token)).EnumerateArray().Single().GetProperty("status").GetString().ShouldBe("Aktywne");
    }

    [Fact]
    public async Task Odwolanie_zgody_przez_klienta_konczy_dostep_natychmiast_takze_dla_aktywnego_tokenu()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var group = await w.CreateGroupAsync("G");
        var op = await w.AddOperatorAsync("Operator", group);
        var link = await w.LinkByClientInvitationAsync(klient, klient.AccountantRoleId);
        await w.SetAccessAsync(klient, ("Grupa", group, klient.AccountantRoleId));
        var (_, token) = await w.SwitchAsync(op, klient.TenantId);
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.OK);

        using (var revoke = await w.Api.PostAsync($"/api/v1/dostep-biura/powiazania/{link}/odwolaj", null, klient.OwnerToken))
        {
            await BiuroWorld.JsonAsync(revoke, HttpStatusCode.OK);
        }

        // Ten sam, jeszcze ważny token nie daje już żadnego dostępu (każde żądanie weryfikuje zgodę od nowa).
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, Terminy, token!, BiuroWorld.Termin())).ShouldBe(HttpStatusCode.Forbidden);
        (await w.SwitchAsync(op, klient.TenantId)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await w.Api.StatusOfAsync(HttpMethod.Put, $"{BiuroWorld.Baza}/{w.BiuroId}/klienci/{klient.TenantId}/dostep", w.Owner.Token, new { wpisy = Array.Empty<object>() })).ShouldBe(HttpStatusCode.NotFound);

        // Klient nadal ma własne dane i widzi odwołanie.
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, klient.OwnerToken)).ShouldBe(HttpStatusCode.OK);
        (await w.Api.GetJsonAsync("/api/v1/dostep-biura/powiazania", klient.OwnerToken)).EnumerateArray().Single().GetProperty("status").GetString().ShouldBe("Odwolane");
        // Odwołanego powiązania nie da się wskrzesić zatwierdzeniem.
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/dostep-biura/powiazania/{link}/zatwierdz", klient.OwnerToken, new { rolaIds = new[] { klient.AccountantRoleId } })).ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Odwolanie_przez_biuro_i_prosba_biura_z_zatwierdzeniem_klienta()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var link = await w.LinkByOfficeRequestAsync(klient, klient.ViewerRoleId);
        await w.SetAccessAsync(klient, ("Osoba", w.Owner.UserId, klient.ViewerRoleId));
        var (status, token) = await w.SwitchAsync(w.Owner, klient.TenantId);
        status.ShouldBe(HttpStatusCode.OK);
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.OK);

        using (var revoke = await w.Api.PostAsync($"{BiuroWorld.Baza}/{w.BiuroId}/powiazania/{link}/odwolaj", null, w.Owner.Token))
        {
            await BiuroWorld.JsonAsync(revoke, HttpStatusCode.OK);
        }

        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Macierz_nie_przekroczy_sufitu_rol_i_nie_nadaje_roli_wlasciciela()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var group = await w.CreateGroupAsync("G");
        await w.LinkByClientInvitationAsync(klient, klient.ViewerRoleId);

        using var over = await w.Api.SendAsync(HttpMethod.Put, $"{BiuroWorld.Baza}/{w.BiuroId}/klienci/{klient.TenantId}/dostep",
            new { wpisy = new[] { new { podmiotTyp = "Grupa", podmiotId = group, rolaId = klient.AccountantRoleId } } }, w.Owner.Token);
        over.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await over.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("macierz.rola_poza_sufitem");

        var owner = await w.Api.RoleIdAsync(klient.OwnerToken, "Owner");
        (await w.Api.StatusOfAsync(HttpMethod.Post, "/api/v1/dostep-biura/powiazania", klient.OwnerToken, new { biuroId = w.BiuroId, rolaIds = new[] { owner } })).ShouldBe(HttpStatusCode.BadRequest);

        using var unknown = await w.Api.SendAsync(HttpMethod.Put, $"{BiuroWorld.Baza}/{w.BiuroId}/klienci/{klient.TenantId}/dostep",
            new { wpisy = new[] { new { podmiotTyp = "Grupa", podmiotId = Guid.CreateVersion7(), rolaId = klient.ViewerRoleId } } }, w.Owner.Token);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Zmiany_grup_dzialaja_od_razu_usuniecie_z_grupy_i_zawieszenie_odbieraja_dostep()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var group = await w.CreateGroupAsync("G");
        var op = await w.AddOperatorAsync("Operator", group);
        await w.LinkByClientInvitationAsync(klient, klient.AccountantRoleId);
        await w.SetAccessAsync(klient, ("Grupa", group, klient.AccountantRoleId));
        var (_, token) = await w.SwitchAsync(op, klient.TenantId);
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.OK);

        await w.SetGroupMembersAsync(group); // operator wypada z grupy
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.Forbidden);
        await w.SetGroupMembersAsync(group, op.UserId);
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.OK);

        using (var suspend = await w.Api.SendAsync(HttpMethod.Put, $"{BiuroWorld.Baza}/{w.BiuroId}/czlonkowie/{op.UserId}", new { rola = "Operator", grupy = new[] { group }, aktywny = false }, w.Owner.Token))
        {
            await BiuroWorld.JsonAsync(suspend, HttpStatusCode.OK);
        }

        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Get, $"{BiuroWorld.Baza}/{w.BiuroId}", op.Token)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Operator_w_kontekscie_klienta_nie_zarzadza_biurem_zgoda_ani_czlonkami_firmy()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var op = await w.AddOperatorAsync("Operator");
        var link = await w.LinkByClientInvitationAsync(klient, klient.AccountantRoleId);
        await w.SetAccessAsync(klient, ("Osoba", op.UserId, klient.AccountantRoleId));
        var (_, token) = await w.SwitchAsync(op, klient.TenantId);

        // Rola Accountant daje zapis danych, ale nie administrację firmy ani zgodę biura (uprawnienia tylko dla właściciela są odfiltrowane).
        (await w.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/dostep-biura/powiazania", token!)).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/dostep-biura/powiazania/{link}/zatwierdz", token!, new { rolaIds = new[] { klient.AccountantRoleId } })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/dostep-biura/powiazania/{link}/odwolaj", token!)).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/klucze-api", token!)).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, "/api/v1/klienci-firmy/zaproszenia", token!, new { email = AuthApi.NewEmail() })).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Audyt_dzialan_operatora_w_firmie_klienta_ma_aktora_OfficeOperator_i_dziennik_dla_wlasciciela()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var op = await w.AddOperatorAsync("Operator");
        await w.LinkByClientInvitationAsync(klient, klient.AccountantRoleId);
        await w.SetAccessAsync(klient, ("Osoba", op.UserId, klient.AccountantRoleId));
        var (_, token) = await w.SwitchAsync(op, klient.TenantId);
        (await w.Api.StatusOfAsync(HttpMethod.Post, Terminy, token!, BiuroWorld.Termin("Wpis biura"))).ShouldBe(HttpStatusCode.Created);
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, token!)).ShouldBe(HttpStatusCode.OK);

        var log = await w.Api.GetJsonAsync("/api/v1/dostep-biura/dziennik", klient.OwnerToken);
        var entries = log.EnumerateArray().ToList();
        entries.ShouldNotBeEmpty();
        entries.ShouldAllBe(e => e.GetProperty("actorType").GetString() == "OfficeOperator");
        entries.ShouldAllBe(e => e.GetProperty("actorId").GetGuid() == op.UserId && e.GetProperty("biuroId").GetGuid() == w.BiuroId);
        entries.Select(e => e.GetProperty("action").GetString()).ShouldContain("UtworzTerminWlasny");
        entries.Select(e => e.GetProperty("action").GetString()).ShouldContain(a => a!.StartsWith("Odczyt:", StringComparison.Ordinal));

        // Łańcuch audytu firmy nadal się weryfikuje (nowe pole nie psuje hashy).
        using var verify = await w.Api.PostAsync("/api/v1/audyt/weryfikacja", null, klient.OwnerToken);
        (await BiuroWorld.JsonAsync(verify, HttpStatusCode.OK)).GetProperty("ok").GetBoolean().ShouldBeTrue();
        // Ogólny audyt firmy też zawiera te wpisy z aktorem OfficeOperator.
        (await w.Api.GetJsonAsync("/api/v1/audyt", klient.OwnerToken)).GetProperty("items").EnumerateArray()
            .Any(e => e.GetProperty("actorType").GetString() == "OfficeOperator").ShouldBeTrue();
    }

    [Fact]
    public async Task Widok_zbiorczy_ma_metryki_per_firma_tylko_dla_klientow_z_dostepem()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var a = await w.CreateClientAsync("Klient A");
        var b = await w.CreateClientAsync("Klient B");
        var op = await w.AddOperatorAsync("Operator");
        await w.LinkByClientInvitationAsync(a, a.ViewerRoleId);
        await w.LinkByClientInvitationAsync(b, b.ViewerRoleId);
        await w.SetAccessAsync(a, ("Osoba", op.UserId, a.ViewerRoleId));
        using (var termin = await w.Api.PostAsync(Terminy, new { tytul = "Za tydzień", data = "2026-01-05", czestotliwosc = "Brak", interwal = 1, przesuniecie = "Brak", przypomnijDniWczesniej = Dni1, aktywny = true }, a.OwnerToken))
        {
            termin.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var dashboard = (await w.Api.GetJsonAsync($"{BiuroWorld.Baza}/{w.BiuroId}/klienci", op.Token)).EnumerateArray().ToList();
        dashboard.Count.ShouldBe(2);
        var withAccess = dashboard.Single(k => k.GetProperty("tenantId").GetGuid() == a.TenantId);
        withAccess.GetProperty("maDostep").GetBoolean().ShouldBeTrue();
        withAccess.GetProperty("metryki").GetProperty("terminyWKrotce").GetInt32().ShouldBe(1);
        withAccess.GetProperty("metryki").GetProperty("najblizszyTerminTytul").GetString().ShouldBe("Za tydzień");
        var without = dashboard.Single(k => k.GetProperty("tenantId").GetGuid() == b.TenantId);
        without.GetProperty("maDostep").GetBoolean().ShouldBeFalse();
        without.GetProperty("metryki").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Uzytkownik_klient_ma_tylko_odczyt_wybranych_zasobow_i_nie_zarzadza_dostepem_biura()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var email = AuthApi.NewEmail();
        var user = await w.Api.RegisterAndLoginAsync(email);
        using (var invite = await w.Api.PostAsync("/api/v1/klienci-firmy/zaproszenia", new { email }, klient.OwnerToken))
        {
            await BiuroWorld.JsonAsync(invite, HttpStatusCode.Created);
        }

        await factory.DrainOutboxAsync();
        var token = factory.Emails.TokenFor(email, "zaproszenie do firmy");
        using (var accept = await w.Api.PostAsync($"/api/v1/me/zaproszenia/{Uri.EscapeDataString(token)}/akceptuj", null, user.AccessToken))
        {
            accept.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var clientToken = await w.Api.SwitchAsync(user.AccessToken, klient.TenantId);
        (await w.Api.StatusOfAsync(HttpMethod.Get, Terminy, clientToken)).ShouldBe(HttpStatusCode.OK);
        (await w.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci", clientToken)).ShouldBe(HttpStatusCode.OK);
        (await w.Api.StatusOfAsync(HttpMethod.Post, Terminy, clientToken, BiuroWorld.Termin())).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/dostep-biura/powiazania", clientToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/czlonkowie", clientToken)).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, "/api/v1/klienci-firmy/zaproszenia", clientToken, new { email = AuthApi.NewEmail() })).ShouldBe(HttpStatusCode.Forbidden);
        var role = (await w.Api.GetJsonAsync("/api/v1/role", klient.OwnerToken)).EnumerateArray().Single(r => r.GetProperty("kodSzablonu").GetString() == "Klient");
        role.GetProperty("uprawnienia").EnumerateArray().Select(u => u.GetString()).ShouldAllBe(u => u!.EndsWith(".odczyt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Role_biura_ograniczaja_eskalacje_operator_nie_nadaje_wlasciciela_asystent_nie_zarzadza()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var op = await w.AddOperatorAsync("Operator");
        var assistant = await w.AddOperatorAsync("Asystent");
        var baza = $"{BiuroWorld.Baza}/{w.BiuroId}";

        (await w.Api.StatusOfAsync(HttpMethod.Post, $"{baza}/zaproszenia", op.Token, new { email = AuthApi.NewEmail(), rola = "Wlasciciel", grupy = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"{baza}/zaproszenia", op.Token, new { email = AuthApi.NewEmail(), rola = "Operator", grupy = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"{baza}/zaproszenia", op.Token, new { email = AuthApi.NewEmail(), rola = "Asystent", grupy = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.Created);
        (await w.Api.StatusOfAsync(HttpMethod.Put, $"{baza}/czlonkowie/{w.Owner.UserId}", op.Token, new { rola = "Asystent", grupy = Array.Empty<Guid>(), aktywny = true })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Put, $"{baza}/czlonkowie/{op.UserId}", op.Token, new { rola = "Wlasciciel", grupy = Array.Empty<Guid>(), aktywny = true })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"{baza}/grupy", op.Token, new { nazwa = "Grupa operatora", opis = (string?)null })).ShouldBe(HttpStatusCode.Created);
        (await w.Api.StatusOfAsync(HttpMethod.Put, baza, op.Token, new { nazwa = "Zmiana" })).ShouldBe(HttpStatusCode.Forbidden);

        (await w.Api.StatusOfAsync(HttpMethod.Post, $"{baza}/grupy", assistant.Token, new { nazwa = "Nie", opis = (string?)null })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"{baza}/zaproszenia", assistant.Token, new { email = AuthApi.NewEmail(), rola = "Asystent", grupy = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"{baza}/powiazania", assistant.Token, new { tenantId = Guid.CreateVersion7() })).ShouldBe(HttpStatusCode.Forbidden);
        (await w.Api.StatusOfAsync(HttpMethod.Get, $"{baza}/czlonkowie", assistant.Token)).ShouldBe(HttpStatusCode.OK);

        // Ostatni właściciel jest chroniony.
        (await w.Api.StatusOfAsync(HttpMethod.Put, $"{baza}/czlonkowie/{w.Owner.UserId}", w.Owner.Token, new { rola = "Operator", grupy = Array.Empty<Guid>(), aktywny = true })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await w.Api.StatusOfAsync(HttpMethod.Delete, $"{baza}/czlonkowie/{w.Owner.UserId}", w.Owner.Token)).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Walidacja_i_brak_uwierzytelnienia()
    {
        var api = new AuthApi(factory);
        var user = await api.RegisterAndLoginAsync();
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/biuro", user.AccessToken, new { nazwa = "" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/biuro", user.AccessToken, new { nazwa = new string('x', 201) })).ShouldBe(HttpStatusCode.BadRequest);

        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var baza = $"{BiuroWorld.Baza}/{w.BiuroId}";
        (await api.StatusOfAsync(HttpMethod.Post, $"{baza}/zaproszenia", w.Owner.Token, new { email = "nie-email", rola = "Operator", grupy = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{baza}/zaproszenia", w.Owner.Token, new { email = AuthApi.NewEmail(), rola = "Szef", grupy = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{baza}/grupy", w.Owner.Token, new { nazwa = " ", opis = (string?)null })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{baza}/klienci/{Guid.CreateVersion7()}/dostep", w.Owner.Token, new { wpisy = new[] { new { podmiotTyp = "Cos", podmiotId = Guid.CreateVersion7(), rolaId = Guid.CreateVersion7() } } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{baza}/zaproszenia", w.Owner.Token, new { email = AuthApi.NewEmail(), rola = "Operator", grupy = new[] { Guid.CreateVersion7() } })).ShouldBe(HttpStatusCode.NotFound);

        foreach (var path in new[] { "/api/v1/biuro", $"/api/v1/biuro/{w.BiuroId}", $"/api/v1/biuro/{w.BiuroId}/klienci", "/api/v1/dostep-biura/powiazania", "/api/v1/dostep-biura/dziennik" })
        {
            using var anonymous = await api.SendAsync(HttpMethod.Get, path);
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, path);
        }
    }

    [Fact]
    public async Task Zaproszenie_do_biura_jest_zwiazane_z_emailem_i_jednorazowe()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var invited = AuthApi.NewEmail();
        using (var invite = await w.Api.PostAsync($"{BiuroWorld.Baza}/{w.BiuroId}/zaproszenia", new { email = invited, rola = "Operator", grupy = Array.Empty<Guid>() }, w.Owner.Token))
        {
            invite.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        await factory.DrainOutboxAsync();
        var token = Uri.EscapeDataString(factory.Emails.TokenFor(invited, "zaproszenie do biura"));
        var stranger = await w.RegisterUserAsync();
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/me/zaproszenia-biura/{token}/akceptuj", stranger.Token)).ShouldBe(HttpStatusCode.NotFound);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/me/zaproszenia-biura/{token}x/akceptuj", stranger.Token)).ShouldBe(HttpStatusCode.NotFound);
        (await w.Api.StatusOfAsync(HttpMethod.Get, $"{BiuroWorld.Baza}/{w.BiuroId}", stranger.Token)).ShouldBe(HttpStatusCode.NotFound);

        var rightUser = await w.Api.RegisterAndLoginAsync(invited);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/me/zaproszenia-biura/{token}/akceptuj", rightUser.AccessToken)).ShouldBe(HttpStatusCode.OK);
        (await w.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/me/zaproszenia-biura/{token}/akceptuj", rightUser.AccessToken)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Klucz_API_nie_ma_dostepu_do_biura_a_istniejace_klucze_firmy_dzialaja_po_odwolaniu_biura()
    {
        var w = await new BiuroWorld(factory).CreateOfficeAsync();
        var klient = await w.CreateClientAsync();
        var link = await w.LinkByClientInvitationAsync(klient, klient.ViewerRoleId);
        using var create = await w.Api.PostAsync("/api/v1/klucze-api", new { nazwa = "Agent", uprawnienia = KalOdczyt, dniWaznosci = 30 }, klient.OwnerToken);
        var key = (await BiuroWorld.JsonAsync(create, HttpStatusCode.Created)).GetProperty("sekret").GetString()!;

        async Task<HttpStatusCode> WithKey(string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
            request.Headers.Add("X-Api-Key", key);
            using var response = await w.Api.Client.SendAsync(request, TestContext.Current.CancellationToken);
            return response.StatusCode;
        }

        (await WithKey(Terminy)).ShouldBe(HttpStatusCode.OK);
        (await WithKey("/api/v1/biuro")).ShouldNotBe(HttpStatusCode.OK);
        (await WithKey("/api/v1/dostep-biura/powiazania")).ShouldNotBe(HttpStatusCode.OK);
        using (var revoke = await w.Api.PostAsync($"/api/v1/dostep-biura/powiazania/{link}/odwolaj", null, klient.OwnerToken))
        {
            await BiuroWorld.JsonAsync(revoke, HttpStatusCode.OK);
        }

        (await WithKey(Terminy)).ShouldBe(HttpStatusCode.OK);
    }
}
