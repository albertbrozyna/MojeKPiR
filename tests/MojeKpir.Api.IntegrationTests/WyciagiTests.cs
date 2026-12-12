using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

internal static class JsonDecimalExtensions
{
    /// <summary>API zwraca kwoty jako ciągi znaków (bez utraty precyzji).</summary>
    public static decimal Dec(this JsonElement e) =>
        decimal.Parse(e.ValueKind == JsonValueKind.String ? e.GetString()! : e.GetRawText(), System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Import wyciągów bankowych (ADR-056): authz, walidacja, podgląd/zatwierdzenie, idempotencja, duplikaty, salda, szyfrowanie IBAN, izolacja, backup.</summary>
public sealed class WyciagiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Baza = "/api/v1/wyciagi";
    private const string IbanFirmy = "PL61109010140000071219812874";
    private const string IbanKontrahenta = "PL27114020040000300201355387";

    private static string Mt940(
        string rachunek = IbanFirmy, string otwarcie = "C1000,00", string zamkniecie = "C1139,50", string waluta = "PLN", params string[] transakcje)
    {
        var tx = transakcje.Length > 0 ? transakcje : [Tx(2, "D", "100,50", "ACME SP Z OO", "Faktura 1", "BANKREF1"), Tx(3, "C", "250,00", "Jan Kowalski", "Wplata", "REF123"), Tx(4, "D", "10,00", "Bank", "Oplata", "NONREF")];
        return $":20:STMT\n:25:{rachunek}\n:60F:{otwarcie[0]}261201{waluta}{otwarcie[1..]}\n{string.Join('\n', tx)}\n:62F:{zamkniecie[0]}261204{waluta}{zamkniecie[1..]}\n-";
    }

    private static string Tx(int dzien, string znak, string kwota, string nazwa, string tytul, string referencja) =>
        $":61:2612{dzien:00}{znak}{kwota}NTRF{referencja}\n:86:020?00PRZELEW?20{tytul}?32{nazwa}?38{IbanKontrahenta}";

    private async Task<(AuthApi Api, string Owner, string Viewer, string None, string Other, Guid Rachunek)> SetupAsync(string iban = IbanFirmy)
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var rachunek = await CreateRachunekAsync(api, token, iban);
        return (api, token, viewer.AccessToken, none.AccessToken, otherToken, rachunek);
    }

    private static async Task<Guid> CreateRachunekAsync(AuthApi api, string token, string iban, string? waluta = null)
    {
        using var r = await api.PostAsync("/api/v1/firma/rachunki", new { iban, nazwaBanku = "Bank testowy", waluta }, token);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    private static MultipartFormDataContent Formularz(Guid? rachunek, string? tresc, string nazwa = "wyciag.sta", string? parser = null, Guid? profil = null, bool? potwierdz = null, byte[]? bajty = null)
    {
        var form = new MultipartFormDataContent("test-boundary-" + Guid.CreateVersion7().ToString("N"));
        if (rachunek is not null)
        {
            form.Add(new StringContent(rachunek.Value.ToString()), "rachunekId");
        }

        if (parser is not null)
        {
            form.Add(new StringContent(parser), "parser");
        }

        if (profil is not null)
        {
            form.Add(new StringContent(profil.Value.ToString()), "profilId");
        }

        if (potwierdz is not null)
        {
            form.Add(new StringContent(potwierdz.Value ? "true" : "false"), "potwierdzOstrzezenia");
        }

        if (tresc is not null || bajty is not null)
        {
            form.Add(new ByteArrayContent(bajty ?? Encoding.UTF8.GetBytes(tresc!)), "plik", nazwa);
        }

        return form;
    }

    private static async Task<HttpResponseMessage> WyslijAsync(AuthApi api, string sciezka, string? token, MultipartFormDataContent form)
    {
        using (form)
        {
            return await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, sciezka, form, token);
        }
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        var tekst = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        r.StatusCode.ShouldBe(expected, tekst);
        return JsonSerializer.Deserialize<JsonElement>(tekst);
    }

    private static async Task<JsonElement> PodgladAsync(AuthApi api, string token, Guid rachunek, string tresc, string? parser = null, Guid? profil = null)
    {
        using var r = await WyslijAsync(api, $"{Baza}/podglad", token, Formularz(rachunek, tresc, parser: parser, profil: profil));
        return await BodyAsync(r, HttpStatusCode.OK);
    }

    private static async Task<JsonElement> ZatwierdzAsync(
        AuthApi api, string token, Guid rachunek, string tresc, HttpStatusCode oczekiwany = HttpStatusCode.Created, string? parser = null, Guid? profil = null, bool? potwierdz = null, string nazwa = "wyciag.sta")
    {
        using var r = await WyslijAsync(api, Baza, token, Formularz(rachunek, tresc, nazwa, parser, profil, potwierdz));
        return await BodyAsync(r, oczekiwany);
    }

    private static async Task<JsonElement> TransakcjeAsync(AuthApi api, string token, string query) => (await api.GetJsonAsync($"{Baza}/transakcje{query}", token)).GetProperty("items");

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_obcy_tenant()
    {
        var (api, owner, viewer, none, other, rachunek) = await SetupAsync();
        var import = (await ZatwierdzAsync(api, owner, rachunek, Mt940())).GetProperty("import").GetProperty("id").GetGuid();
        var odczyt = new[] { Baza, $"{Baza}/parsery", $"{Baza}/{import}", $"{Baza}/{import}/transakcje", $"{Baza}/transakcje", $"{Baza}/profile-csv" };

        foreach (var sciezka in odczyt)
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, none)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, viewer)).ShouldBe(HttpStatusCode.OK, sciezka);
        }

        // Zapis: brak tokena → 401, rola tylko do odczytu / bez uprawnień → 403 (także dla uploadu).
        foreach (var token in new[] { viewer, none })
        {
            using var podglad = await WyslijAsync(api, $"{Baza}/podglad", token, Formularz(rachunek, Mt940()));
            podglad.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            using var zatwierdz = await WyslijAsync(api, Baza, token, Formularz(rachunek, Mt940()));
            zatwierdz.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{import}", token)).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/profile-csv", token, ProfilCsv())).ShouldBe(HttpStatusCode.Forbidden);
        }

        using (var bezTokena = await WyslijAsync(api, Baza, null, Formularz(rachunek, Mt940())))
        {
            bezTokena.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/profile-csv", string.Empty, ProfilCsv())).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{import}", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);

        // Obcy tenant: 404 (nie 403) i brak przecieku na listach.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{import}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{import}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{import}/transakcje", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync(Baza, other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await TransakcjeAsync(api, other, string.Empty)).GetArrayLength().ShouldBe(0);
        using var obcyRachunek = await WyslijAsync(api, Baza, other, Formularz(rachunek, Mt940()));
        obcyRachunek.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Walidacja_pliku_rachunku_parsera_i_filtrow()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();

        using (var brakPliku = await WyslijAsync(api, Baza, owner, Formularz(rachunek, null)))
        {
            brakPliku.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var brakRachunku = await WyslijAsync(api, Baza, owner, Formularz(null, Mt940())))
        {
            brakRachunku.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var nieistniejacy = await WyslijAsync(api, Baza, owner, Formularz(Guid.CreateVersion7(), Mt940())))
        {
            nieistniejacy.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        foreach (var (tresc, parser) in new (string, string?)[] { ("to nie jest wyciag", null), (Mt940(), "nieznany"), ("<a/>", "camt053"), ("a;b", "csv"), (":20:X\n:61:zle\n", "mt940") })
        {
            using var r = await WyslijAsync(api, Baza, owner, Formularz(rachunek, tresc, parser: parser));
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{parser}: {tresc}");
        }

        // Za duży plik → 413.
        using (var duzy = await WyslijAsync(api, Baza, owner, Formularz(rachunek, null, bajty: new byte[6 * 1024 * 1024])))
        {
            duzy.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        }

        // Pusty plik, nieistniejący profil.
        using (var pusty = await WyslijAsync(api, Baza, owner, Formularz(rachunek, string.Empty, bajty: [])))
        {
            pusty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var profil = await WyslijAsync(api, Baza, owner, Formularz(rachunek, "a;b", parser: "csv", profil: Guid.CreateVersion7())))
        {
            profil.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        foreach (var query in new[] { "?kierunek=zly", "?q=a", "?dataOd=2026-12-10&dataDo=2026-12-01", "?kwotaOd=10&kwotaDo=1", "?iban=!!", "?kursor=zly" })
        {
            (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/transakcje{query}", owner)).ShouldBe(HttpStatusCode.BadRequest, query);
        }

        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}?kursor=zly", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Podglad_niczego_nie_zapisuje_a_zatwierdzenie_zapisuje_import_transakcje_i_zalacznik()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        var podglad = await PodgladAsync(api, owner, rachunek, Mt940());
        podglad.GetProperty("parser").GetString().ShouldBe("mt940");
        podglad.GetProperty("liczbaTransakcji").GetInt32().ShouldBe(3);
        podglad.GetProperty("liczbaNowych").GetInt32().ShouldBe(3);
        podglad.GetProperty("saldoPoczatkowe").Dec().ShouldBe(1000m);
        podglad.GetProperty("saldoKoncowe").Dec().ShouldBe(1139.50m);
        podglad.GetProperty("sumaUznan").Dec().ShouldBe(250m);
        podglad.GetProperty("sumaObciazen").Dec().ShouldBe(-110.50m);
        podglad.GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);
        podglad.GetProperty("transakcje")[0].GetProperty("kontrahentIbanMaskowany").GetString().ShouldBe("PL**…5387");
        (await api.GetJsonAsync(Baza, owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await TransakcjeAsync(api, owner, string.Empty)).GetArrayLength().ShouldBe(0);

        var wynik = await ZatwierdzAsync(api, owner, rachunek, Mt940(), nazwa: "styczen.sta");
        var import = wynik.GetProperty("import");
        wynik.GetProperty("powtorzony").GetBoolean().ShouldBeFalse();
        import.GetProperty("liczbaTransakcji").GetInt32().ShouldBe(3);
        import.GetProperty("okresOd").GetString().ShouldBe("2026-12-02");
        import.GetProperty("okresDo").GetString().ShouldBe("2026-12-04");
        import.GetProperty("nazwaPliku").GetString().ShouldBe("styczen.sta");
        import.GetProperty("rachunekFirmyId").GetGuid().ShouldBe(rachunek);
        var importId = import.GetProperty("id").GetGuid();
        var zalacznikId = import.GetProperty("zalacznikId").GetGuid();

        var transakcje = await TransakcjeAsync(api, owner, $"?rachunekId={rachunek}");
        transakcje.GetArrayLength().ShouldBe(3);
        var pierwsza = transakcje.EnumerateArray().Single(t => t.GetProperty("referencja").GetString() == "REF123");
        pierwsza.GetProperty("kwota").Dec().ShouldBe(250m);
        pierwsza.GetProperty("waluta").GetString().ShouldBe("PLN");
        pierwsza.GetProperty("kontrahentNazwa").GetString().ShouldBe("Jan Kowalski");
        pierwsza.GetProperty("kontrahentIbanMaskowany").GetString().ShouldBe("PL**…5387");
        pierwsza.GetProperty("tytul").GetString().ShouldBe("Wplata");
        pierwsza.GetProperty("saldoPo").Dec().ShouldBe(1149.50m);
        pierwsza.ToString().ShouldNotContain(IbanKontrahenta);

        var wImporcie = await api.GetJsonAsync($"{Baza}/{importId}/transakcje", owner);
        wImporcie.GetProperty("items").GetArrayLength().ShouldBe(3);
        (await api.GetJsonAsync($"{Baza}/{importId}", owner)).GetProperty("sha256").GetString()!.Length.ShouldBe(64);

        // Plik źródłowy jest załącznikiem importu (moduł załączników), z treścią identyczną jak wysłana.
        var zalaczniki = await api.GetJsonAsync($"/api/v1/zalaczniki?wlascicielTyp=wyciag&wlascicielId={importId}", owner);
        zalaczniki.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(zalacznikId);
        using var tresc = await api.SendAsync(HttpMethod.Get, $"/api/v1/zalaczniki/{zalacznikId}/tresc", null, owner);
        Encoding.UTF8.GetString(await tresc.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(Mt940());
    }

    [Fact]
    public async Task Ponowny_import_tego_samego_pliku_jest_idempotentny()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        var pierwszy = await ZatwierdzAsync(api, owner, rachunek, Mt940());
        var drugi = await ZatwierdzAsync(api, owner, rachunek, Mt940(), HttpStatusCode.OK);
        drugi.GetProperty("powtorzony").GetBoolean().ShouldBeTrue();
        drugi.GetProperty("import").GetProperty("id").GetGuid().ShouldBe(pierwszy.GetProperty("import").GetProperty("id").GetGuid());
        (await TransakcjeAsync(api, owner, string.Empty)).GetArrayLength().ShouldBe(3);
        (await api.GetJsonAsync(Baza, owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await PodgladAsync(api, owner, rachunek, Mt940())).GetProperty("istniejacyImportId").GetGuid().ShouldBe(pierwszy.GetProperty("import").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Nakladajace_sie_pliki_pomijaja_duplikaty_a_prawdziwe_powtorzenia_w_jednym_pliku_sa_zachowane()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        await ZatwierdzAsync(api, owner, rachunek, Mt940());

        // Drugi plik: wszystkie transakcje już znane (ten sam dzień/kwota/tytuł/referencja), inna kolejność; salda ciągłe.
        var prawidlowy = Mt940(
            otwarcie: "C1000,00", zamkniecie: "C1139,50",
            transakcje: [Tx(3, "C", "250,00", "Jan Kowalski", "Wplata", "REF123"), Tx(4, "D", "10,00", "Bank", "Oplata", "NONREF"), Tx(2, "D", "100,50", "ACME SP Z OO", "Faktura 1", "BANKREF1")]);
        var wynik = await ZatwierdzAsync(api, owner, rachunek, prawidlowy + "\n");
        wynik.GetProperty("import").GetProperty("liczbaTransakcji").GetInt32().ShouldBe(0);
        wynik.GetProperty("import").GetProperty("liczbaPominietychDuplikatow").GetInt32().ShouldBe(3);
        (await TransakcjeAsync(api, owner, string.Empty)).GetArrayLength().ShouldBe(3);

        // Dwie identyczne transakcje w jednym pliku to dwie transakcje (numer wystąpienia); ponowny import takiego pliku niczego nie dubluje.
        var dwie = Mt940(otwarcie: "C0,00", zamkniecie: "C20,00", transakcje: [Tx(10, "C", "10,00", "Sklep", "Zwrot", "R1"), Tx(10, "C", "10,00", "Sklep", "Zwrot", "R1")]);
        var drugi = await ZatwierdzAsync(api, owner, rachunek, dwie, potwierdz: true);
        drugi.GetProperty("import").GetProperty("liczbaTransakcji").GetInt32().ShouldBe(2);
        (await TransakcjeAsync(api, owner, "?q=Zwrot")).GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Niezgodnosc_sald_i_brak_ciaglosci_wymagaja_potwierdzenia()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        var zleSaldo = Mt940(zamkniecie: "C9999,00");
        var podglad = await PodgladAsync(api, owner, rachunek, zleSaldo);
        podglad.GetProperty("ostrzezenia").EnumerateArray().Single().GetString()!.ShouldContain("Niezgodność sald");

        var odmowa = await ZatwierdzAsync(api, owner, rachunek, zleSaldo, HttpStatusCode.UnprocessableEntity);
        odmowa.GetProperty("code").GetString().ShouldBe("wyciagi.ostrzezenia");
        (await api.GetJsonAsync(Baza, owner)).GetProperty("items").GetArrayLength().ShouldBe(0);

        var przyjety = await ZatwierdzAsync(api, owner, rachunek, zleSaldo, potwierdz: true);
        przyjety.GetProperty("import").GetProperty("ostrzezeniaPotwierdzone").GetBoolean().ShouldBeTrue();

        // Następny okres z saldem początkowym różnym od końcowego poprzedniego importu (9999,00) → brak ciągłości.
        var kolejny = $":20:S2\n:25:{IbanFirmy}\n:60F:C261220PLN1000,00\n{Tx(21, "D", "5,00", "Sklep", "Zakup", "K1")}\n:62F:C261221PLN995,00\n-";
        var p2 = await PodgladAsync(api, owner, rachunek, kolejny);
        p2.GetProperty("ostrzezenia").EnumerateArray().Single().GetString()!.ShouldContain("Brak ciągłości sald");
        (await ZatwierdzAsync(api, owner, rachunek, kolejny, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("wyciagi.ostrzezenia");

        // Ciągły następny okres przechodzi bez ostrzeżeń.
        var ciagly = $":20:S3\n:25:{IbanFirmy}\n:60F:C261220PLN9999,00\n{Tx(21, "D", "5,00", "Sklep", "Zakup", "K2")}\n:62F:C261221PLN9994,00\n-";
        (await PodgladAsync(api, owner, rachunek, ciagly)).GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);
        await ZatwierdzAsync(api, owner, rachunek, ciagly);
    }

    [Fact]
    public async Task Rachunek_i_waluta_w_pliku_musza_zgadzac_sie_z_rachunkiem_firmy()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        var inny = Mt940(rachunek: "PL10105000997603123456789123");
        var r1 = await ZatwierdzAsync(api, owner, rachunek, inny, HttpStatusCode.BadRequest);
        r1.GetProperty("code").GetString().ShouldBe("wyciagi.rachunek_niezgodny");
        var r2 = await ZatwierdzAsync(api, owner, rachunek, Mt940(waluta: "EUR"), HttpStatusCode.BadRequest);
        r2.GetProperty("code").GetString().ShouldBe("wyciagi.waluta_niezgodna");
        (await api.GetJsonAsync(Baza, owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    private static object ProfilCsv(string nazwa = "Bank testowy", string? kwota = "Kwota") => new
    {
        nazwa,
        mapowanie = new
        {
            separator = ";", kodowanie = "utf-8", pominWierszy = 0, maNaglowek = true, formatDaty = "dd.MM.yyyy", separatorDziesietny = ",", kolumnaDataKsiegowania = "Data", kolumnaKwota = kwota,
            kolumnaKontrahent = "Kontrahent", kolumnaIban = "Rachunek", kolumnyTytulu = new[] { "Tytul" }, kolumnaReferencja = "Ref", kolumnaSaldo = "Saldo",
        },
    };

    [Fact]
    public async Task Profile_csv_crud_walidacja_unikalnosc_i_import_wedlug_profilu_z_saldami_z_kolumny()
    {
        var (api, owner, _, _, other, rachunek) = await SetupAsync();
        using var utworzony = await api.PostAsync($"{Baza}/profile-csv", ProfilCsv(), owner);
        var profil = (await BodyAsync(utworzony, HttpStatusCode.Created)).GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/profile-csv", owner, ProfilCsv())).ShouldBe(HttpStatusCode.Conflict);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/profile-csv", owner, ProfilCsv(nazwa: ""))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/profile-csv", owner, ProfilCsv(nazwa: "Bez kwoty", kwota: null))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.GetJsonAsync($"{Baza}/profile-csv", other)).GetArrayLength().ShouldBe(0);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/profile-csv/{profil}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Baza}/profile-csv/{profil}", other, ProfilCsv("Cudzy"))).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/profile-csv/{profil}", other)).ShouldBe(HttpStatusCode.NotFound);

        // Plik z kolumną salda w kolejności malejącej (najnowsze na górze): łańcuch sald ustala kolejność i salda wyciągu.
        const string csv = "Data;Kwota;Kontrahent;Rachunek;Tytul;Ref;Saldo\r\n04.12.2026;-10,00;Bank;;Oplata;C3;1139,50\r\n03.12.2026;250,00;Jan;27 1140 2004 0000 3002 0135 5387;Wplata;C2;1149,50\r\n02.12.2026;-100,50;\"ACME; SP\";;Faktura;C1;899,50\r\n";
        var podglad = await PodgladAsync(api, owner, rachunek, csv, profil: profil);
        podglad.GetProperty("parser").GetString().ShouldBe("csv");
        podglad.GetProperty("saldoPoczatkowe").Dec().ShouldBe(1000m);
        podglad.GetProperty("saldoKoncowe").Dec().ShouldBe(1139.50m);
        podglad.GetProperty("transakcje")[0].GetProperty("referencja").GetString().ShouldBe("C1");
        podglad.GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);

        var wynik = await ZatwierdzAsync(api, owner, rachunek, csv, profil: profil, nazwa: "bank.csv");
        wynik.GetProperty("import").GetProperty("parser").GetString().ShouldBe("csv");
        var tx = await TransakcjeAsync(api, owner, $"?iban={IbanKontrahenta}");
        tx.EnumerateArray().Single().GetProperty("kontrahentNazwa").GetString().ShouldBe("Jan");

        // Zmiana i usunięcie profilu.
        using var zmieniony = await api.SendAsync(HttpMethod.Put, $"{Baza}/profile-csv/{profil}", ProfilCsv("Nowa nazwa"), owner);
        (await BodyAsync(zmieniony, HttpStatusCode.OK)).GetProperty("nazwa").GetString().ShouldBe("Nowa nazwa");
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/profile-csv/{profil}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.GetJsonAsync($"{Baza}/profile-csv", owner)).GetArrayLength().ShouldBe(0);

        // Brak ciągłości łańcucha sald w pliku → ostrzeżenie.
        using var profil2 = await api.PostAsync($"{Baza}/profile-csv", ProfilCsv(), owner);
        var id2 = (await BodyAsync(profil2, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var zepsuty = "Data;Kwota;Kontrahent;Rachunek;Tytul;Ref;Saldo\n02.12.2026;-10,00;A;;T;R1;90,00\n03.12.2026;5,00;B;;T;R2;999,00\n";
        (await PodgladAsync(api, owner, rachunek, zepsuty, profil: id2)).GetProperty("ostrzezenia").EnumerateArray().Single().GetString()!.ShouldContain("łańcuch");
    }

    private const string Camt = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.02"><BkToCstmrStmt><Stmt>
          <Acct><Id><IBAN>PL61109010140000071219812874</IBAN></Id></Acct>
          <Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy="PLN">500.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-12-01</Dt></Dt></Bal>
          <Bal><Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp><Amt Ccy="PLN">480.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-12-02</Dt></Dt></Bal>
          <Ntry><Amt Ccy="PLN">20.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><BookgDt><Dt>2026-12-02</Dt></BookgDt><AcctSvcrRef>X1</AcctSvcrRef>
            <NtryDtls><TxDtls><RltdPties><Cdtr><Nm>Sklep XYZ</Nm></Cdtr></RltdPties><RmtInf><Ustrd>Zakupy</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>
        </Stmt></BkToCstmrStmt></Document>
        """;

    [Fact]
    public async Task Camt053_autodetekcja_import_i_odrzucenie_xxe()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        var wynik = await ZatwierdzAsync(api, owner, rachunek, Camt, nazwa: "camt.xml");
        wynik.GetProperty("import").GetProperty("parser").GetString().ShouldBe("camt053");
        (await TransakcjeAsync(api, owner, "?q=Sklep")).GetArrayLength().ShouldBe(1);

        const string xxe = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.02\"><BkToCstmrStmt><Stmt><Ntry><Amt Ccy=\"PLN\">1</Amt><CdtDbtInd>CRDT</CdtDbtInd><AddtlNtryInf>&x;</AddtlNtryInf><BookgDt><Dt>2026-12-02</Dt></BookgDt></Ntry></Stmt></BkToCstmrStmt></Document>";
        using var r = await WyslijAsync(api, Baza, owner, Formularz(rachunek, xxe, parser: "camt053"));
        r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Katalog_parserow_i_filtry_transakcji()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        var parsery = (await api.GetJsonAsync($"{Baza}/parsery", owner)).EnumerateArray().Select(p => p.GetProperty("kod").GetString()).ToList();
        parsery.ShouldBe(["camt053", "csv", "mt940"]);
        await ZatwierdzAsync(api, owner, rachunek, Mt940());

        (await TransakcjeAsync(api, owner, "?kierunek=wplyw")).GetArrayLength().ShouldBe(1);
        (await TransakcjeAsync(api, owner, "?kierunek=wydatek")).GetArrayLength().ShouldBe(2);
        (await TransakcjeAsync(api, owner, "?dataOd=2026-12-03&dataDo=2026-12-03")).GetArrayLength().ShouldBe(1);
        (await TransakcjeAsync(api, owner, "?kwotaOd=-100.50&kwotaDo=-100.50")).GetArrayLength().ShouldBe(1);
        (await TransakcjeAsync(api, owner, "?q=acme")).GetArrayLength().ShouldBe(1);
        (await TransakcjeAsync(api, owner, "?q=%25%25")).GetArrayLength().ShouldBe(0);
        (await TransakcjeAsync(api, owner, $"?iban={IbanKontrahenta}")).GetArrayLength().ShouldBe(3);
        (await TransakcjeAsync(api, owner, "?iban=PL10105000997603123456789123")).GetArrayLength().ShouldBe(0);
        (await TransakcjeAsync(api, owner, $"?rachunekId={Guid.CreateVersion7()}")).GetArrayLength().ShouldBe(0);

        var strona1 = await api.GetJsonAsync($"{Baza}/transakcje?limit=2", owner);
        strona1.GetProperty("items").GetArrayLength().ShouldBe(2);
        var kursor = strona1.GetProperty("nextCursor").GetString();
        kursor.ShouldNotBeNull();
        (await api.GetJsonAsync($"{Baza}/transakcje?limit=2&kursor={Uri.EscapeDataString(kursor)}", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Iban_kontrahenta_jest_zaszyfrowany_w_bazie_a_nigdy_jawny_w_api()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenantId, owner) = await api.CreateFirmAsync(login.AccessToken);
        var rachunek = await CreateRachunekAsync(api, owner, IbanFirmy);
        await ZatwierdzAsync(api, owner, rachunek, Mt940());
        await using var c = new NpgsqlConnection(factory.OwnerConnectionString);
        await c.OpenAsync(TestContext.Current.CancellationToken);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", c))
        {
            set.Parameters.AddWithValue("t", tenantId.ToString());
            await set.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        await using var cmd = new NpgsqlCommand("SELECT kontrahent_iban_zaszyfrowany, kontrahent_iban_indeks, kontrahent_iban_maskowany, tytul FROM transakcje_bankowe", c);
        await using var reader = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var wiersze = 0;
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            wiersze++;
            reader.GetString(0).ShouldNotContain(IbanKontrahenta);
            reader.GetString(0).ShouldNotBeEmpty();
            reader.GetString(1).Length.ShouldBe(64);
            reader.GetString(2).ShouldBe("PL**…5387");
        }

        wiersze.ShouldBe(3);
        (await api.GetJsonAsync($"{Baza}/transakcje", owner)).ToString().ShouldNotContain(IbanKontrahenta);
    }

    [Fact]
    public async Task Wycofanie_importu_usuwa_transakcje_i_zalacznik_i_pozwala_zaimportowac_ponownie()
    {
        var (api, owner, _, _, _, rachunek) = await SetupAsync();
        var wynik = await ZatwierdzAsync(api, owner, rachunek, Mt940());
        var importId = wynik.GetProperty("import").GetProperty("id").GetGuid();
        var zalacznikId = wynik.GetProperty("import").GetProperty("zalacznikId").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{importId}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{importId}", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await TransakcjeAsync(api, owner, string.Empty)).GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync($"/api/v1/zalaczniki/{zalacznikId}", owner)).GetProperty("usuniety").GetBoolean().ShouldBeTrue();

        var ponownie = await ZatwierdzAsync(api, owner, rachunek, Mt940());
        ponownie.GetProperty("powtorzony").GetBoolean().ShouldBeFalse();
        (await TransakcjeAsync(api, owner, string.Empty)).GetArrayLength().ShouldBe(3);
    }

    [Fact]
    public async Task Backup_round_trip_przywraca_import_transakcje_iban_i_zalacznik()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (_, owner) = await api.CreateFirmAsync(login.AccessToken);
        var rachunekA = await CreateRachunekAsync(api, owner, IbanFirmy);
        await ZatwierdzAsync(api, owner, rachunekA, Mt940());

        using var backupResponse = await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = "bardzo-dlugie-haslo-testowe-1" }, owner);
        var backup = (await BodyAsync(backupResponse, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/{backup}", owner)).GetProperty("status").GetString().ShouldBe("Gotowy");
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        var archiwum = await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Encoding.UTF8.GetString(archiwum).ShouldNotContain(IbanKontrahenta);

        var (_, docelowy) = await api.CreateFirmAsync(login.AccessToken, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("bardzo-dlugie-haslo-testowe-1"), "haslo");
        form.Add(new ByteArrayContent(archiwum), "plik", "kopia.mkbk");
        using var restore = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy);
        restore.StatusCode.ShouldBe(HttpStatusCode.Accepted, await restore.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var restoreId = (await restore.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restoreId}", docelowy)).GetProperty("status").GetString().ShouldBe("Gotowy");

        var importy = (await api.GetJsonAsync(Baza, docelowy)).GetProperty("items");
        var import = importy.EnumerateArray().Single();
        import.GetProperty("liczbaTransakcji").GetInt32().ShouldBe(3);
        var nowyRachunek = import.GetProperty("rachunekFirmyId").GetGuid();
        nowyRachunek.ShouldNotBe(rachunekA);
        (await TransakcjeAsync(api, docelowy, $"?iban={IbanKontrahenta}&rachunekId={nowyRachunek}")).GetArrayLength().ShouldBe(3);
        var zalacznik = import.GetProperty("zalacznikId").GetGuid();
        using var tresc = await api.SendAsync(HttpMethod.Get, $"/api/v1/zalaczniki/{zalacznik}/tresc", null, docelowy);
        Encoding.UTF8.GetString(await tresc.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(Mt940());

        // Hash deduplikacji przeżył restore: ponowny import tego samego pliku w nowej firmie jest rozpoznany jako powtórzony.
        (await ZatwierdzAsync(api, docelowy, nowyRachunek, Mt940(), HttpStatusCode.OK)).GetProperty("powtorzony").GetBoolean().ShouldBeTrue();
    }
}
