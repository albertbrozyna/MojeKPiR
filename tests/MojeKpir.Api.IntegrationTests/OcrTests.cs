using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Odczyt danych z dokumentów (ADR-060): authz, walidacja, szkic jako propozycja, akceptacja z kontrahentem (dedup NIP), szyfrowanie wyniku, retencja, izolacja.</summary>
public sealed class OcrTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Baza = "/api/v1/ocr/zadania";

    private sealed record Srodowisko(AuthApi Api, Guid TenantId, string Owner, string Viewer, string None, string Other, Guid Kontrahent);

    private async Task<Srodowisko> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, token, "Dostawca", "1234563218");
        return new Srodowisko(api, tenantId, token, viewer.AccessToken, none.AccessToken, otherToken, kontrahent);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        var tekst = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        r.StatusCode.ShouldBe(expected, tekst);
        return tekst.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(tekst);
    }

    private static async Task<Guid> UploadAsync(Srodowisko s, byte[] plik, string nazwa = "faktura.pdf") =>
        (await ZalacznikiTestData.UploadAsync(s.Api, s.Owner, s.Kontrahent, plik, nazwa)).GetProperty("id").GetGuid();

    private static byte[] Faktura(string numer = "FV/12/2026", string nipSprzedawcy = "5260250274") =>
        SyntheticDocuments.Pdf(SyntheticDocuments.InvoiceLines(number: numer, sellerNip: nipSprzedawcy));

    private async Task<JsonElement> ZlecIGotowaAsync(Srodowisko s, Guid zalacznik)
    {
        using var r = await s.Api.PostAsync(Baza, new { zalacznikId = zalacznik }, s.Owner);
        var zadanie = await BodyAsync(r, HttpStatusCode.Accepted);
        r.Headers.Location!.ToString().ShouldEndWith($"/api/v1/ocr/zadania/{zadanie.GetProperty("id").GetGuid()}");
        zadanie.GetProperty("status").GetString().ShouldBe("Oczekuje");
        await factory.DrainOutboxAsync();
        return await s.Api.GetJsonAsync($"{Baza}/{zadanie.GetProperty("id").GetGuid()}", s.Owner);
    }

    private async Task<string> RolaZUprawnieniamiAsync(Srodowisko s, params string[] uprawnienia)
    {
        var member = await s.Api.AddMemberAsync(factory, s.Owner, s.TenantId, "Viewer");
        using var create = await s.Api.PostAsync("/api/v1/role", new { nazwa = "OCR " + Guid.CreateVersion7(), uprawnienia }, s.Owner);
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rola = (await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{member.UserId}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{member.UserId}/role/{await s.Api.RoleIdAsync(s.Owner, "Viewer")}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        return member.AccessToken;
    }

    // ---------- autoryzacja ----------

    [Fact]
    public async Task Brak_tokena_zle_role_i_brak_uprawnien_daja_401_i_403()
    {
        var s = await SetupAsync();
        var zalacznik = await UploadAsync(s, Faktura());
        var body = new { zalacznikId = zalacznik };
        var id = Guid.CreateVersion7();

        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Get, Baza, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", string.Empty, new { pola = new { } })).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/ocr/mozliwosci", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);

        // Viewer: tylko odczyt (ocr.odczyt) — nie zleca i nie akceptuje.
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, s.Viewer, body)).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", s.Viewer, new { pola = new { } })).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/odrzuc", s.Viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Get, Baza, s.Viewer)).ShouldBe(HttpStatusCode.OK);
        (await s.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/ocr/mozliwosci", s.Viewer)).ShouldBe(HttpStatusCode.OK);

        // Członek bez uprawnień: nic.
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, s.None, body)).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Get, Baza, s.None)).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}", s.None)).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/ocr/mozliwosci", s.None)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Zlecenie_wymaga_uprawnien_do_zalacznikow_i_ich_wlasciciela()
    {
        var s = await SetupAsync();
        var zalacznik = await UploadAsync(s, Faktura());

        var bezZalacznikow = await RolaZUprawnieniamiAsync(s, "ocr.zlec", "ocr.odczyt", "kontrahenci.odczyt");
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, bezZalacznikow, new { zalacznikId = zalacznik })).ShouldBe(HttpStatusCode.Forbidden);

        // Ma zalaczniki.odczyt, ale nie ma uprawnienia właściciela (kontrahenci.odczyt) — załącznik jest dla niego „niewidoczny”.
        var bezWlasciciela = await RolaZUprawnieniamiAsync(s, "ocr.zlec", "ocr.odczyt", "zalaczniki.odczyt");
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, bezWlasciciela, new { zalacznikId = zalacznik })).ShouldBe(HttpStatusCode.NotFound);

        var pelny = await RolaZUprawnieniamiAsync(s, "ocr.zlec", "ocr.odczyt", "zalaczniki.odczyt", "kontrahenci.odczyt");
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, pelny, new { zalacznikId = zalacznik })).ShouldBe(HttpStatusCode.Accepted);
    }

    // ---------- walidacja ----------

    [Fact]
    public async Task Walidacja_zlecenia_pusty_id_nieznany_zalacznik_typ_i_brak_silnika()
    {
        var s = await SetupAsync();

        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, s.Owner, new { zalacznikId = Guid.Empty })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, s.Owner, new { zalacznikId = Guid.CreateVersion7() })).ShouldBe(HttpStatusCode.NotFound);
        var pdf = await UploadAsync(s, Faktura());
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, s.Owner, new { zalacznikId = pdf, wersja = 0 })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, s.Owner, new { zalacznikId = pdf, wersja = 7 })).ShouldBe(HttpStatusCode.NotFound);

        // Tekst jawny nie jest obsługiwany (tylko PDF, PNG, JPEG).
        var tekst = await UploadAsync(s, Encoding.UTF8.GetBytes("zwykly tekst"), "notatka.txt");
        using var typ = await s.Api.PostAsync(Baza, new { zalacznikId = tekst }, s.Owner);
        (await BodyAsync(typ, HttpStatusCode.BadRequest)).GetProperty("code").GetString().ShouldBe("ocr.typ_nieobslugiwany");

        // PNG bez skonfigurowanego Tesseracta: czytelny błąd zamiast cichego niepowodzenia.
        var png = await UploadAsync(s, SyntheticDocuments.BlankPng(), "skan.png");
        using var brak = await s.Api.PostAsync(Baza, new { zalacznikId = png }, s.Owner);
        (await BodyAsync(brak, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("ocr.brak_silnika");

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}?status=Nieznany", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}?kursor=%7Bzle%7D", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    // ---------- ścieżka szczęśliwa ----------

    [Fact]
    public async Task Zlecenie_tworzy_szkic_z_pewnoscia_i_zrodlem_i_jest_idempotentne()
    {
        var s = await SetupAsync();
        var zalacznik = await UploadAsync(s, Faktura());
        var zadanie = await ZlecIGotowaAsync(s, zalacznik);

        zadanie.GetProperty("status").GetString().ShouldBe("Gotowe");
        zadanie.GetProperty("silnik").GetString().ShouldBe("pdf-tekst");
        zadanie.GetProperty("ekstraktory").GetString().ShouldBe("reguly-pl");
        var pola = zadanie.GetProperty("szkic").GetProperty("pola");
        pola.GetProperty("numerFaktury").GetProperty("wartosc").GetString().ShouldBe("FV/12/2026");
        pola.GetProperty("sprzedawcaNip").GetProperty("wartosc").GetString().ShouldBe("5260250274");
        pola.GetProperty("brutto").GetProperty("wartosc").GetString().ShouldBe("1230.00");
        pola.GetProperty("brutto").GetProperty("pewnosc").Dec().ShouldBeGreaterThan(0.9m);
        pola.GetProperty("brutto").GetProperty("zrodlo").GetProperty("strona").GetInt32().ShouldBe(1);
        pola.GetProperty("iban").GetProperty("wartosc").GetString().ShouldBe("PL61109010140000071219812874");

        // Ponowne zlecenie tej samej wersji zwraca to samo zadanie (bez duplikatu).
        using var ponownie = await s.Api.PostAsync(Baza, new { zalacznikId = zalacznik }, s.Owner);
        (await BodyAsync(ponownie, HttpStatusCode.Accepted)).GetProperty("id").GetGuid().ShouldBe(zadanie.GetProperty("id").GetGuid());

        var lista = await s.Api.GetJsonAsync($"{Baza}?zalacznikId={zalacznik}", s.Owner);
        lista.GetProperty("items").GetArrayLength().ShouldBe(1);
        lista.GetProperty("items")[0].TryGetProperty("szkic", out var szkicNaLiscie).ShouldBeTrue();
        (szkicNaLiscie.ValueKind is JsonValueKind.Null).ShouldBeTrue("lista nie ujawnia szkiców");

        var mozliwosci = await s.Api.GetJsonAsync("/api/v1/ocr/mozliwosci", s.Viewer);
        mozliwosci.GetProperty("silniki").EnumerateArray().Single(x => x.GetProperty("kod").GetString() == "pdf-tekst").GetProperty("dostepny").GetBoolean().ShouldBeTrue();
        mozliwosci.GetProperty("silniki").EnumerateArray().Single(x => x.GetProperty("kod").GetString() == "tesseract").GetProperty("dostepny").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Pdf_bez_warstwy_tekstowej_konczy_sie_bledem_a_zlecenie_mozna_powtorzyc_po_odrzuceniu()
    {
        var s = await SetupAsync();
        var zalacznik = await UploadAsync(s, SyntheticDocuments.PdfWithoutText(), "skan.pdf");
        var zadanie = await ZlecIGotowaAsync(s, zalacznik);

        zadanie.GetProperty("status").GetString().ShouldBe("Blad");
        zadanie.GetProperty("kodBledu").GetString().ShouldBe("ocr.brak_warstwy_tekstowej");
        zadanie.GetProperty("szkic").ValueKind.ShouldBe(JsonValueKind.Null);
        var id = zadanie.GetProperty("id").GetGuid();
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", s.Owner, new { pola = new { } })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/odrzuc", s.Owner)).ShouldBe(HttpStatusCode.OK);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/odrzuc", s.Owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        using var nowe = await s.Api.PostAsync(Baza, new { zalacznikId = zalacznik }, s.Owner);
        (await BodyAsync(nowe, HttpStatusCode.Accepted)).GetProperty("id").GetGuid().ShouldNotBe(id);
    }

    [Fact]
    public async Task Uszkodzony_pdf_ma_kod_bledu_bez_tresci_pliku()
    {
        var s = await SetupAsync();
        var zalacznik = await UploadAsync(s, Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << /Broken >> endobj\n%%EOF\n"), "zepsuty.pdf");
        var zadanie = await ZlecIGotowaAsync(s, zalacznik);

        zadanie.GetProperty("status").GetString().ShouldBe("Blad");
        zadanie.GetProperty("kodBledu").GetString().ShouldBe("ocr.pdf_nieczytelny");
    }

    // ---------- akceptacja i kontrahent ----------

    [Fact]
    public async Task Akceptacja_zapisuje_poprawiony_szkic_i_tworzy_kontrahenta_z_deduplikacja_po_nip()
    {
        var s = await SetupAsync();
        var zadanie = await ZlecIGotowaAsync(s, await UploadAsync(s, Faktura()));
        var id = zadanie.GetProperty("id").GetGuid();
        var pola = zadanie.GetProperty("szkic").GetProperty("pola").EnumerateObject().ToDictionary(p => p.Name, p => (string?)p.Value.GetProperty("wartosc").GetString());
        pola["numerFaktury"] = "FV/12/2026/POPR";

        using var r = await s.Api.PostAsync($"{Baza}/{id}/akceptuj", new { pola, kontrahent = new { rola = "sprzedawca", tryb = "powiaz" } }, s.Owner);
        var wynik = await BodyAsync(r, HttpStatusCode.OK);
        wynik.GetProperty("kontrahentAkcja").GetString().ShouldBe("utworzony");
        var kontrahentId = wynik.GetProperty("kontrahentId").GetGuid();
        wynik.GetProperty("zadanie").GetProperty("status").GetString().ShouldBe("Zaakceptowane");

        var kontrahent = await s.Api.GetJsonAsync($"/api/v1/kontrahenci/{kontrahentId}", s.Owner);
        kontrahent.GetProperty("data").GetProperty("kontrahent").GetProperty("nazwa").GetString().ShouldBe("ACME Sp. z o.o.");
        kontrahent.GetProperty("data").GetProperty("kontrahent").GetProperty("identyfikator").GetString().ShouldBe("5260250274");
        kontrahent.GetProperty("data").GetProperty("kontrahent").GetProperty("dostawca").GetBoolean().ShouldBeTrue();

        // Zapisany szkic jest wersją człowieka (pole poprawione = wpis ręczny, niezmienione zachowują źródło).
        var zapisany = await s.Api.GetJsonAsync($"{Baza}/{id}", s.Owner);
        zapisany.GetProperty("status").GetString().ShouldBe("Zaakceptowane");
        zapisany.GetProperty("kontrahentId").GetGuid().ShouldBe(kontrahentId);
        var zp = zapisany.GetProperty("szkic").GetProperty("pola");
        zp.GetProperty("numerFaktury").GetProperty("ekstraktor").GetString().ShouldBe("reczne");
        zp.GetProperty("brutto").GetProperty("ekstraktor").GetString().ShouldBe("reguly-pl");
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", s.Owner, new { pola })).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Druga faktura tego samego sprzedawcy: kontrahent już istnieje → powiązanie (bez duplikatu), a tryb „aktualizuj” zmienia nazwę.
        var drugie = await ZlecIGotowaAsync(s, await UploadAsync(s, Faktura("FV/13/2026"), "druga.pdf"));
        var pola2 = drugie.GetProperty("szkic").GetProperty("pola").EnumerateObject().ToDictionary(p => p.Name, p => (string?)p.Value.GetProperty("wartosc").GetString());
        using var powiaz = await s.Api.PostAsync($"{Baza}/{drugie.GetProperty("id").GetGuid()}/akceptuj", new { pola = pola2, kontrahent = new { rola = "sprzedawca", tryb = "powiaz" } }, s.Owner);
        var p = await BodyAsync(powiaz, HttpStatusCode.OK);
        p.GetProperty("kontrahentAkcja").GetString().ShouldBe("powiazany");
        p.GetProperty("kontrahentId").GetGuid().ShouldBe(kontrahentId);

        var trzecie = await ZlecIGotowaAsync(s, await UploadAsync(s, Faktura("FV/14/2026"), "trzecia.pdf"));
        var pola3 = trzecie.GetProperty("szkic").GetProperty("pola").EnumerateObject().ToDictionary(x => x.Name, x => (string?)x.Value.GetProperty("wartosc").GetString());
        pola3["sprzedawcaNazwa"] = "ACME Nowa Nazwa Sp. z o.o.";
        using var aktualizuj = await s.Api.PostAsync($"{Baza}/{trzecie.GetProperty("id").GetGuid()}/akceptuj", new { pola = pola3, kontrahent = new { rola = "sprzedawca", tryb = "aktualizuj" } }, s.Owner);
        (await BodyAsync(aktualizuj, HttpStatusCode.OK)).GetProperty("kontrahentAkcja").GetString().ShouldBe("zaktualizowany");
        (await s.Api.GetJsonAsync($"/api/v1/kontrahenci/{kontrahentId}", s.Owner)).GetProperty("data").GetProperty("kontrahent").GetProperty("nazwa").GetString().ShouldBe("ACME Nowa Nazwa Sp. z o.o.");
    }

    [Fact]
    public async Task Akceptacja_waliduje_pola_i_wymaga_uprawnien_do_kontrahentow()
    {
        var s = await SetupAsync();
        var zadanie = await ZlecIGotowaAsync(s, await UploadAsync(s, Faktura()));
        var id = zadanie.GetProperty("id").GetGuid();

        using var zlyNip = await s.Api.PostAsync($"{Baza}/{id}/akceptuj", new { pola = new Dictionary<string, string?> { ["sprzedawcaNip"] = "5260250275", ["brutto"] = "12,5" } }, s.Owner);
        var blad = await BodyAsync(zlyNip, HttpStatusCode.BadRequest);
        blad.GetProperty("code").GetString().ShouldBe("ocr.szkic_niepoprawny");
        var szczegoly = blad.GetProperty("errors").ToString();
        szczegoly.ShouldContain("sprzedawcaNip");
        szczegoly.ShouldContain("brutto");

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", s.Owner, new { pola = new Dictionary<string, string?> { ["nieznane"] = "x" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", s.Owner, new { pola = new { }, kontrahent = new { rola = "ktos", tryb = "powiaz" } })).ShouldBe(HttpStatusCode.BadRequest);

        // Kontrahent bez NIP/nazwy w szkicu → błąd walidacji, a nic nie zostaje zapisane.
        using var bezNip = await s.Api.PostAsync($"{Baza}/{id}/akceptuj", new { pola = new Dictionary<string, string?> { ["numerFaktury"] = "1" }, kontrahent = new { rola = "nabywca", tryb = "powiaz" } }, s.Owner);
        (await BodyAsync(bezNip, HttpStatusCode.BadRequest)).GetProperty("code").GetString().ShouldBe("ocr.brak_danych_kontrahenta");
        (await s.Api.GetJsonAsync($"{Baza}/{id}", s.Owner)).GetProperty("status").GetString().ShouldBe("Gotowe");

        // Akceptujący bez kontrahenci.edycja może zatwierdzić szkic, ale nie utworzyć kontrahenta.
        var akceptujacy = await RolaZUprawnieniamiAsync(s, "ocr.akceptuj", "ocr.odczyt");
        var pola = zadanie.GetProperty("szkic").GetProperty("pola").EnumerateObject().ToDictionary(p => p.Name, p => (string?)p.Value.GetProperty("wartosc").GetString());
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", akceptujacy, new { pola, kontrahent = new { rola = "sprzedawca", tryb = "powiaz" } })).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", akceptujacy, new { pola })).ShouldBe(HttpStatusCode.OK);
    }

    // ---------- wynik zaszyfrowany, retencja ----------

    [Fact]
    public async Task Wynik_jest_szyfrowany_w_bazie_a_retencja_go_usuwa_ale_zachowuje_zaakceptowany()
    {
        var s = await SetupAsync();
        var gotowe = await ZlecIGotowaAsync(s, await UploadAsync(s, Faktura()));
        var zaakceptowane = await ZlecIGotowaAsync(s, await UploadAsync(s, Faktura("FV/20/2026"), "druga.pdf"));
        var idGotowe = gotowe.GetProperty("id").GetGuid();
        var idZaakceptowane = zaakceptowane.GetProperty("id").GetGuid();
        var pola = zaakceptowane.GetProperty("szkic").GetProperty("pola").EnumerateObject().ToDictionary(p => p.Name, p => (string?)p.Value.GetProperty("wartosc").GetString());
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{idZaakceptowane}/akceptuj", s.Owner, new { pola })).ShouldBe(HttpStatusCode.OK);

        await using (var polaczenie = new NpgsqlConnection(factory.OwnerConnectionString))
        {
            await polaczenie.OpenAsync(TestContext.Current.CancellationToken);
            // RLS jest wymuszone także dla właściciela tabeli — ustawiamy kontekst firmy tak jak robi to aplikacja.
            await using (var kontekst = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", polaczenie))
            {
                kontekst.Parameters.AddWithValue("t", s.TenantId.ToString());
                await kontekst.ExecuteScalarAsync(TestContext.Current.CancellationToken);
            }

            await using var odczyt = new NpgsqlCommand("SELECT wynik_zaszyfrowany FROM ocr_zadania WHERE id = @id", polaczenie);
            odczyt.Parameters.AddWithValue("id", idGotowe);
            var koperta = (string?)await odczyt.ExecuteScalarAsync(TestContext.Current.CancellationToken);
            koperta.ShouldNotBeNullOrEmpty();
            koperta.ShouldNotContain("5260250274");
            koperta.ShouldNotContain("ACME");
            koperta.ShouldNotContain("1230");

            await using var przeterminuj = new NpgsqlCommand("UPDATE ocr_zadania SET wygasa_o = timestamptz '2000-01-01' WHERE id = ANY(@ids)", polaczenie);
            przeterminuj.Parameters.AddWithValue("ids", new[] { idGotowe, idZaakceptowane });
            await przeterminuj.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetServices<IRecurringJob>().Single(j => j.Name == "ocr-retencja").ExecuteAsync(TestContext.Current.CancellationToken);
        }

        var po = await s.Api.GetJsonAsync($"{Baza}/{idGotowe}", s.Owner);
        po.GetProperty("status").GetString().ShouldBe("Wygaslo");
        po.GetProperty("szkic").ValueKind.ShouldBe(JsonValueKind.Null);
        var zostaje = await s.Api.GetJsonAsync($"{Baza}/{idZaakceptowane}", s.Owner);
        zostaje.GetProperty("status").GetString().ShouldBe("Zaakceptowane");
        zostaje.GetProperty("szkic").GetProperty("pola").GetProperty("brutto").GetProperty("wartosc").GetString().ShouldBe("1230.00");
    }

    // ---------- izolacja tenantów ----------

    [Fact]
    public async Task Obcy_tenant_nie_widzi_zadan_i_nie_zleca_odczytu_cudzego_zalacznika()
    {
        var s = await SetupAsync();
        var zalacznik = await UploadAsync(s, Faktura());
        var zadanie = await ZlecIGotowaAsync(s, zalacznik);
        var id = zadanie.GetProperty("id").GetGuid();

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}", s.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/akceptuj", s.Other, new { pola = new { } })).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/odrzuc", s.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Post, Baza, s.Other, new { zalacznikId = zalacznik })).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.GetJsonAsync(Baza, s.Other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await s.Api.GetJsonAsync($"{Baza}?zalacznikId={zalacznik}", s.Other)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }
}
