using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07a-2 (ADR-074): wystawienie faktury → konsument zdarzenia → zapis roboczy w buforze KPiR; idempotencja, okres zamknięty, metoda kasowa, izolacja, authz.</summary>
public sealed class AutoksiegowanieKpirTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Lista = "/api/v1/kpir/autoksiegowanie";
    private const string Wpisy = "/api/v1/kpir/wpisy";
    private static readonly string[] TypyFv = ["FV"];

    private static string K(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    private static object Dane(Guid kontrahent, string dataWystawienia = "2026-12-18", string? dataSprzedazy = "2026-12-15", decimal cena = 100m) => new
    {
        dataWystawienia,
        dataSprzedazy,
        kontrahentId = kontrahent,
        pozycje = new[] { new { nazwa = "Usługa programistyczna", jednostka = "h", ilosc = "2", cenaJednostkowa = K(cena), stawkaVat = "23" } },
    };

    private async Task<(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Accountant, string Other, Guid Kontrahent)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");

        using var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274",
            nazwaPelna = "ACME sp. z o.o.",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
            dataRozpoczeciaEwidencji = "2026-01-01",
        }, token);
        firma.StatusCode.ShouldBe(HttpStatusCode.OK, await firma.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var k = await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", nrLokalu = "5", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, token);
        var kontrahent = (await BodyAsync(k, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var s = await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{MM}/{RRRR}", reset = "miesieczny" }, token);
        s.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (api, tenantId, token, viewer.AccessToken, accountant.AccessToken, otherToken, kontrahent);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        r.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<(Guid Id, JsonElement Faktura)> WystawAsync(AuthApi api, string token, object dane)
    {
        using var szkic = await api.PostAsync("/api/v1/faktury", dane, token);
        var id = (await BodyAsync(szkic, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var wystawiona = await api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, token);
        return (id, await BodyAsync(wystawiona, HttpStatusCode.OK));
    }

    private static async Task<List<JsonElement>> RejestrAsync(AuthApi api, string token, string? status = null) =>
        [.. (await api.GetJsonAsync(status is null ? Lista : $"{Lista}?status={status}", token)).EnumerateArray()];

    [Fact]
    public async Task Wystawiona_faktura_trafia_do_bufora_ksiegi_jako_zapis_roboczy()
    {
        var (api, _, owner, viewer, _, other, kontrahent) = await SetupAsync();
        var (id, faktura) = await WystawAsync(api, owner, Dane(kontrahent));
        await factory.DrainOutboxAsync();

        var rejestr = await RejestrAsync(api, owner);
        rejestr.Count.ShouldBe(1);
        rejestr[0].GetProperty("status").GetString().ShouldBe("WpisUtworzony");
        rejestr[0].GetProperty("dokumentId").GetGuid().ShouldBe(id);
        rejestr[0].GetProperty("regula").GetString().ShouldBe("faktura.sprzedaz");
        rejestr[0].GetProperty("dataZdarzenia").GetString().ShouldBe("2026-12-15"); // art. 14 ust. 1c: wykonanie usługi, nie później niż faktura

        var wpisy = (await api.GetJsonAsync($"{Wpisy}?rok=2026&miesiac=12", owner)).GetProperty("items").EnumerateArray().ToList();
        wpisy.Count.ShouldBe(1);
        var wpis = wpisy[0];
        wpis.GetProperty("status").GetString().ShouldBe("Roboczy");
        wpis.GetProperty("lp").ValueKind.ShouldBe(JsonValueKind.Null);
        wpis.GetProperty("id").GetGuid().ShouldBe(rejestr[0].GetProperty("wpisId").GetGuid());
        wpis.GetProperty("wersjaWzoru").GetString().ShouldBe("2026");
        wpis.GetProperty("dokumentZrodlowyId").GetGuid().ShouldBe(id);
        wpis.GetProperty("regulaZrodlowa").GetString().ShouldBe("faktura.sprzedaz");
        decimal.Parse(wpis.GetProperty("kwoty").GetProperty("przychod_sprzedaz").GetString()!, CultureInfo.InvariantCulture).ShouldBe(200m); // netto, nie brutto
        var teksty = wpis.GetProperty("teksty");
        teksty.GetProperty("numer_dowodu").GetString().ShouldBe(faktura.GetProperty("numer").GetString());
        teksty.GetProperty("identyfikator_podatkowy").GetString().ShouldBe("1234563218");
        teksty.TryGetProperty("kontrahent_nazwa", out _).ShouldBeFalse(); // wzór 2026: identyfikator zamiast nazwy i adresu
        wpis.GetProperty("kodKrajuIdentyfikatora").GetString().ShouldBe("PL");

        // Izolacja: obca firma nie widzi rejestru ani zapisu; Viewer widzi rejestr (kpir.odczyt).
        (await RejestrAsync(api, other)).Count.ShouldBe(0);
        (await api.GetJsonAsync($"{Wpisy}?rok=2026", other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await RejestrAsync(api, viewer)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Ksiegowanie_jest_idempotentne_dla_podwojnego_dostarczenia()
    {
        var (api, tenant, owner, _, _, _, kontrahent) = await SetupAsync();
        var (id, _) = await WystawAsync(api, owner, Dane(kontrahent));
        await factory.DrainOutboxAsync();

        // Drugie dostarczenie tego samego zdarzenia (np. po restarcie, poza skrzynką odbiorczą) nie tworzy drugiego zapisu ani rekordu rejestru.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            await ctx.SwitchAsync(new TenantId(tenant), TestContext.Current.CancellationToken);
            var faktury = scope.ServiceProvider.GetRequiredService<MojeKpir.Application.Dokumenty.IFakturaRepository>();
            var faktura = (await faktury.GetAsync(new FakturaId(id), TestContext.Current.CancellationToken))!;
            var handler = scope.ServiceProvider.GetServices<MojeKpir.Application.Abstractions.Messaging.IEventHandler<FakturaWystawiona>>()
                .Single(h => h.GetType().Name == "FakturaWystawionaAutoksiegowanieHandler");
            var zdarzenie = new FakturaWystawiona(
                tenant, id, faktura.TypDokumentu, faktura.Numer!, faktura.DataWystawienia, faktura.DataSprzedazy, faktura.KontrahentId, faktura.Waluta,
                faktura.NettoRazem, faktura.VatRazem, faktura.BruttoRazem);
            await handler.Handle(zdarzenie, TestContext.Current.CancellationToken);
            await handler.Handle(zdarzenie, TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        (await RejestrAsync(api, owner)).Count.ShouldBe(1);
        (await api.GetJsonAsync($"{Wpisy}?rok=2026&miesiac=12", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);

        // Druga linia obrony: unikalność (dokument, reguła) w bazie.
        await using var scope2 = factory.Services.CreateAsyncScope();
        var db = scope2.ServiceProvider.GetRequiredService<AppDbContext>();
        await scope2.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(tenant), TestContext.Current.CancellationToken);
        var istniejacy = await db.Set<WpisKpir>().SingleAsync(w => w.DokumentZrodlowyId == id, TestContext.Current.CancellationToken);
        var duplikat = WpisKpir.UtworzZDokumentu(
            new WpisKpirId(Guid.CreateVersion7()), new TenantId(tenant),
            new WzorKpir("2026", "JPK_PKPIR (3)", [
                new(1, "lp", RodzajPolaKpir.LiczbaPorzadkowa, GrupaPolaKpir.Ewidencyjna), new(2, "data_zdarzenia", RodzajPolaKpir.Data, GrupaPolaKpir.Ewidencyjna),
                new(3, "numer_dowodu", RodzajPolaKpir.Tekst, GrupaPolaKpir.Dowod), new(4, "opis_zdarzenia", RodzajPolaKpir.Tekst, GrupaPolaKpir.Opis),
                new(5, "przychod_sprzedaz", RodzajPolaKpir.Kwota, GrupaPolaKpir.Przychod)]),
            new DaneWpisuKpir(
                new DateOnly(2026, 12, 15), false, new Dictionary<string, string?> { ["numer_dowodu"] = "X", ["opis_zdarzenia"] = "Y" }, null,
                new Dictionary<string, decimal> { ["przychod_sprzedaz"] = 1m }),
            null, id, istniejacy.RegulaZrodlowa!, new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero)).Value;
        db.Set<WpisKpir>().Add(duplikat);
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Okres_zamkniety_odrzuca_bez_wyjatku_a_ponowienie_po_odblokowaniu_tworzy_zapis()
    {
        var (api, _, owner, viewer, accountant, other, kontrahent) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/12/zamknij", owner)).ShouldBe(HttpStatusCode.OK);

        var (id, _) = await WystawAsync(api, owner, Dane(kontrahent));
        await factory.DrainOutboxAsync();

        var odrzucone = await RejestrAsync(api, owner, "Odrzucony");
        odrzucone.Count.ShouldBe(1);
        odrzucone[0].GetProperty("kodPowodu").GetString().ShouldBe("kpir.okres_zamkniety");
        odrzucone[0].GetProperty("wpisId").ValueKind.ShouldBe(JsonValueKind.Null);
        (await api.GetJsonAsync($"{Wpisy}?rok=2026&miesiac=12", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        var rid = odrzucone[0].GetProperty("id").GetGuid();

        // Wiadomość z outboxa została obsłużona (brak ponowień i dead-letter) — konsument nie wywrócił przetwarzania.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var nieobsluzone = await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM outbox_messages WHERE processed_at IS NULL AND event_type LIKE 'faktura.issued%'")
                .SingleAsync(TestContext.Current.CancellationToken);
            nieobsluzone.ShouldBe(0);
        }

        // Ponowienie przy nadal zamkniętym okresie — nadal odrzucone (licznik prób rośnie).
        using (var jeszczeRaz = await api.PostAsync($"{Lista}/{rid}/ponow", null, owner))
        {
            var o = await BodyAsync(jeszczeRaz, HttpStatusCode.OK);
            o.GetProperty("status").GetString().ShouldBe("Odrzucony");
            o.GetProperty("liczbaProb").GetInt32().ShouldBe(2);
        }

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/12/odblokuj", owner, new { uzasadnienie = "Uzupełnienie sprzedaży" })).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Lista}/{rid}/ponow", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Lista}/{rid}/ponow", other)).ShouldBe(HttpStatusCode.NotFound);
        using (var ponow = await api.PostAsync($"{Lista}/{rid}/ponow", null, accountant))
        {
            var o = await BodyAsync(ponow, HttpStatusCode.OK);
            o.GetProperty("status").GetString().ShouldBe("WpisUtworzony");
            o.GetProperty("dokumentId").GetGuid().ShouldBe(id);
        }

        (await api.GetJsonAsync($"{Wpisy}?rok=2026&miesiac=12", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);

        // Utworzonego zapisu nie ponawia się.
        using var trzeci = await api.PostAsync($"{Lista}/{rid}/ponow", null, owner);
        (await BodyAsync(trzeci, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.autoksiegowanie_nie_do_ponowienia");
    }

    [Fact]
    public async Task Metoda_kasowa_pomija_ksiegowanie_przychodu_przy_wystawieniu()
    {
        var (api, _, owner, _, _, _, kontrahent) = await SetupAsync();
        using (var metoda = await api.SendAsync(HttpMethod.Put, "/api/v1/kpir/metoda-kasowa/2026", new { przychodPoprzedniegoRoku = "500000", dataOswiadczenia = "2026-02-01", kontynuacja = false }, owner))
        {
            metoda.StatusCode.ShouldBe(HttpStatusCode.OK, await metoda.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        await WystawAsync(api, owner, Dane(kontrahent));
        await factory.DrainOutboxAsync();

        var rejestr = await RejestrAsync(api, owner);
        rejestr.Count.ShouldBe(1);
        rejestr[0].GetProperty("status").GetString().ShouldBe("Pominiety");
        rejestr[0].GetProperty("kodPowodu").GetString().ShouldBe("kpir.autoksiegowanie_metoda_kasowa");
        (await api.GetJsonAsync($"{Wpisy}?rok=2026", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);

        // Pominięcia nie ponawia się (przychód powstanie przy uregulowaniu należności — ewidencja faktur kasowych 07b-1).
        using var ponow = await api.PostAsync($"{Lista}/{rejestr[0].GetProperty("id").GetGuid()}/ponow", null, owner);
        (await BodyAsync(ponow, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.autoksiegowanie_nie_do_ponowienia");
    }

    [Fact]
    public async Task Authz_i_walidacja_rejestru()
    {
        var (api, _, owner, viewer, _, other, kontrahent) = await SetupAsync();
        await WystawAsync(api, owner, Dane(kontrahent));
        await factory.DrainOutboxAsync();
        var rid = (await RejestrAsync(api, owner))[0].GetProperty("id").GetGuid();
        var bezFirmy = (await api.RegisterAndLoginAsync()).AccessToken;

        (await api.StatusOfAsync(HttpMethod.Get, Lista, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Lista}/{rid}/ponow", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, Lista, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, Lista, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Lista}/{rid}/ponow", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Lista}/{rid}/ponow", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Lista}/{Guid.CreateVersion7()}/ponow", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Lista}?status=Cos", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Lista}?limit=0", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Lista}?limit=201", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }
}
