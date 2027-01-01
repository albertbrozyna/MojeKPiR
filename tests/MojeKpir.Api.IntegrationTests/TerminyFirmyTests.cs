using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Terminy VAT, ZUS i PIT w kalendarzu (12b-2, ADR-083): święta, kwoty wg uprawnień, wykonanie, przypomnienia, iCalendar, izolacja, kopia.</summary>
public sealed class TerminyFirmyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Baza = "/api/v1/kalendarz";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<Stan> SetupAsync(string okresVat = "Miesieczny", string forma = "Skala")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-10-01", dataRozpoczeciaDzialalnosci = "2026-10-01",
        }, owner), HttpStatusCode.OK);
        foreach (var (klucz, wartosc) in new[] { ("forma-opodatkowania", forma), ("status-vat", "CzynnyPodatnik"), ("okres-vat", okresVat) })
        {
            await BodyAsync(await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{klucz}", new { odDnia = "2026-10-01", wartosc }, owner), HttpStatusCode.OK);
        }

        return new Stan(api, tenantId, owner, viewer.AccessToken, other);
    }

    private static async Task<Dictionary<string, JsonElement>> WidokAsync(Stan s, string od, string @do, string? token = null) =>
        (await s.Api.GetJsonAsync($"{Baza}?dataOd={od}&dataDo={@do}", token ?? s.Owner)).EnumerateArray().ToDictionary(w => w.GetProperty("id").GetString()!);

    private static string? Pole(JsonElement e, string pole) => e.GetProperty(pole).ValueKind == JsonValueKind.Null ? null : e.GetProperty(pole).ToString();

    private static async Task OznaczAsync(Stan s, string id, bool wykonany, HttpStatusCode kod = HttpStatusCode.NoContent, string? token = null) =>
        (await s.Api.StatusOfAsync(HttpMethod.Put, $"{Baza}/wykonane", token ?? s.Owner, new { id, wykonany })).ShouldBe(kod);

    [Fact]
    public async Task Terminy_z_danych_firmy_omijaja_swieta()
    {
        var s = await SetupAsync();
        var w = await WidokAsync(s, "2026-12-01", "2027-05-31");

        // 25.12.2026 to święto w piątek → poniedziałek 28.12; 20.12.2026 to niedziela → 21.12.
        Pole(w["vat:jpk:2026-11"], "data").ShouldBe("2026-12-28");
        Pole(w["vat:wplata:2026-11"], "data").ShouldBe("2026-12-28");
        Pole(w["zus:2026-11"], "data").ShouldBe("2026-12-21");
        Pole(w["pit:2026-11"], "data").ShouldBe("2026-12-21");
        Pole(w["pit:zeznanie:2026"], "data").ShouldBe("2027-04-30");
        Pole(w["zus:roczne:2026"], "data").ShouldBe("2027-05-20");
        Pole(w["zus:2026-11"], "status").ShouldBe("Zweryfikowane");
        decimal.Parse(Pole(w["zus:2026-11"], "kwota")!, System.Globalization.CultureInfo.InvariantCulture).ShouldBeGreaterThan(0m);
        Pole(w["zus:2027-03"], "kwota").ShouldBeNull();
        Pole(w["pit:2026-11"], "link").ShouldBe("/pit/zaliczki/2026-11");

        // Firma bez ustawień podatkowych nie dostaje terminów (ani błędu).
        (await WidokAsync(s, "2026-12-01", "2027-05-31", s.Other)).ShouldBeEmpty();
    }

    /// <summary>Składający JPK_V7M przesyłają księgę od 2026 r., pozostali od 2027 r.; ryczałtowiec ma JPK_EWP.</summary>
    [Theory]
    [InlineData("Miesieczny", "Skala", "2027-04-30|2028-05-02")]
    [InlineData("Kwartalny", "Liniowy", "2028-05-02")]
    [InlineData("Miesieczny", "Ryczalt", "")]
    public async Task Jpk_pkpir_od_pierwszego_roku_obowiazku(string okresVat, string forma, string daty)
    {
        var s = await SetupAsync(okresVat, forma);
        var w = (await WidokAsync(s, "2027-01-01", "2027-12-31")).Values.Concat((await WidokAsync(s, "2028-01-01", "2028-12-30")).Values).Where(x => Pole(x, "zrodlo") == "kpir-jpk").ToList();
        string.Join('|', w.Select(x => Pole(x, "data"))).ShouldBe(daty);
        w.ShouldAllBe(x => Pole(x, "link") == "/kpir/jpk");
    }

    [Fact]
    public async Task Zawieszenie_zdejmuje_terminy_pelnych_okresow_az_do_wznowienia()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ulgi", new { rodzaj = "Zawieszenie", od = "2026-11-15", @do = "2027-01-31" }, s.Owner), HttpStatusCode.Created);
        var w = await WidokAsync(s, "2026-12-01", "2027-03-31");
        foreach (var klucz in new[] { "vat:jpk:", "vat:wplata:", "zus:", "pit:" })
        {
            w.ShouldContainKey($"{klucz}2026-11"); // miesiąc zawieszony tylko częściowo
            w.ShouldNotContainKey($"{klucz}2026-12");
            w.ShouldNotContainKey($"{klucz}2027-01");
            w.ShouldContainKey($"{klucz}2027-02");
        }
    }

    [Fact]
    public async Task Vat_kwartalny_plik_co_miesiac_a_wplata_raz()
    {
        var s = await SetupAsync("Kwartalny");
        var vat = (await WidokAsync(s, "2026-11-01", "2027-01-31")).Values.Where(x => Pole(x, "zrodlo") == "vat").Select(x => (Pole(x, "id"), Pole(x, "data"))).ToList();
        vat.Count.ShouldBe(4);
        vat.ShouldContain(("vat:jpk:2026-10", "2026-11-25"));
        vat.ShouldContain(("vat:jpk:2026-11", "2026-12-28"));
        vat.ShouldContain(("vat:jpk:2026-12", "2027-01-25"));
        vat.Count(x => x.Item1!.StartsWith("vat:wplata:", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task Kwota_i_odnosnik_wymagaja_uprawnienia_modulu()
    {
        var s = await SetupAsync();
        var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant);
        var rola = (await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "Tylko kalendarz", opis = (string?)null, uprawnienia = Uprawnienia }, s.Owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        var w = await WidokAsync(s, "2026-12-01", "2026-12-31", czlonek.AccessToken);
        Pole(w["zus:2026-11"], "kwota").ShouldBeNull();
        Pole(w["zus:2026-11"], "link").ShouldBeNull();
        Pole(w["zus:2026-11"], "tytul").ShouldBe("Składki ZUS za 2026-11");
        Pole((await WidokAsync(s, "2026-12-01", "2026-12-31", s.Viewer))["zus:2026-11"], "kwota").ShouldNotBeNull();
    }

    private static readonly string[] Uprawnienia = ["kalendarz.odczyt"];

    [Fact]
    public async Task Wykonany_termin_nie_przypomina_i_mozna_cofnac()
    {
        var s = await SetupAsync();
        await OznaczAsync(s, "zus:2026-11", true);
        await OznaczAsync(s, "zus:2026-11", true);
        Pole((await WidokAsync(s, "2026-12-01", "2026-12-31"))["zus:2026-11"], "wykonany").ShouldBe("True");
        await PrzypomnijAsync();

        var tytuly = await TytulyAsync(s);
        tytuly.ShouldContain(t => t.Contains("Zaliczka PIT za 2026-11", StringComparison.Ordinal));
        tytuly.ShouldContain(t => t.Contains("JPK_V7 za 2026-11", StringComparison.Ordinal));
        tytuly.ShouldNotContain(t => t.Contains("ZUS", StringComparison.Ordinal));

        await OznaczAsync(s, "zus:2026-11", false);
        await PrzypomnijAsync();
        (await TytulyAsync(s)).ShouldContain(t => t.Contains("Składki ZUS za 2026-11", StringComparison.Ordinal));

        await OznaczAsync(s, "nieznane:1", true, HttpStatusCode.NotFound);
        await OznaczAsync(s, "", true, HttpStatusCode.BadRequest);
        await OznaczAsync(s, new string('x', 201), true, HttpStatusCode.BadRequest);
        await OznaczAsync(s, "zus:2026-11", true, HttpStatusCode.Forbidden, s.Viewer);
    }

    [Fact]
    public async Task Obca_firma_nie_oznaczy_terminu_wlasnego_i_ma_osobne_wykonania()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.PostAsync($"{Baza}/terminy", Wlasny("Mój, termin; ważny"), s.Owner), HttpStatusCode.Created);
        var id = (await WidokAsync(s, "2026-12-29", "2026-12-29")).Keys.Single();
        await OznaczAsync(s, id, true, HttpStatusCode.NotFound, s.Other);
        await OznaczAsync(s, "zus:2026-11", true, token: s.Other);
        Pole((await WidokAsync(s, "2026-12-01", "2026-12-31"))["zus:2026-11"], "wykonany").ShouldBe("False");
    }

    private static readonly int[] Dni = [1];

    private static object Wlasny(string tytul) => new { tytul, data = "2026-12-29", czestotliwosc = "Brak", interwal = 1, przesuniecie = "Brak", przypomnijDniWczesniej = Dni, aktywny = true };

    [Fact]
    public async Task Eksport_icalendar_bez_wykonanych_i_bez_kwot()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.PostAsync($"{Baza}/terminy", Wlasny("Mój, termin; ważny"), s.Owner), HttpStatusCode.Created);
        await OznaczAsync(s, "zus:2026-11", true);
        using var r = await s.Api.SendAsync(HttpMethod.Get, $"{Baza}/eksport.ics?dataOd=2026-12-01&dataDo=2026-12-31", null, s.Viewer);
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        r.Content.Headers.ContentType!.MediaType.ShouldBe("text/calendar");
        var ics = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ics.ShouldStartWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n");
        ics.ShouldEndWith("END:VCALENDAR\r\n");
        ics.ShouldContain("SUMMARY:Mój\\, termin\\; ważny\r\n");
        ics.ShouldContain("DTSTART;VALUE=DATE:20261228\r\nDTEND;VALUE=DATE:20261229\r\n");
        ics.ShouldNotContain("Składki ZUS za 2026-11");
        ics.Split("\r\n").ShouldAllBe(l => System.Text.Encoding.UTF8.GetByteCount(l) <= 75);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}/eksport.ics?dataOd=2026-12-31&dataDo=2026-12-01", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Wykonania_przechodza_przez_kopie_takze_dla_terminow_wlasnych()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.PostAsync($"{Baza}/terminy", Wlasny("Własny"), s.Owner), HttpStatusCode.Created);
        await OznaczAsync(s, (await WidokAsync(s, "2026-12-29", "2026-12-29")).Keys.Single(), true);
        await OznaczAsync(s, "zus:2026-11", true);

        var backup = (await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Owner);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = (await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Pole(stan, "status").ShouldBe("Gotowy", stan.ToString());

        var w = await WidokAsync(s, "2026-12-01", "2026-12-31", docelowy);
        Pole(w["zus:2026-11"], "wykonany").ShouldBe("True");
        Pole(w.Values.Single(x => Pole(x, "zrodlo") == "wlasny"), "wykonany").ShouldBe("True");
    }

    private async Task PrzypomnijAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KalendarzJobRunner>().RunRemindersOnceAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<List<string>> TytulyAsync(Stan s) =>
        [.. (await s.Api.GetJsonAsync("/api/v1/powiadomienia", s.Owner)).EnumerateArray().Select(p => p.GetProperty("tytul").GetString()!)];
}
