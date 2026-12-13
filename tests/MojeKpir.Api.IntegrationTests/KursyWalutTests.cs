using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Kursy walut: authz, walidacja, happy path, cache (bez ruchu sieciowego — źródło NBP podmienione w fabryce), awarie źródła i uprawnienia tabeli globalnej.</summary>
public sealed class KursyWalutTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/kursy-walut";

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken);
    }

    private static DateOnly D(string s) => DateOnly.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Authz_i_walidacja()
    {
        var (api, owner, viewer, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?waluta=EUR&data=2026-12-10", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        foreach (var zle in new[]
        {
            Url, $"{Url}?waluta=EUR", $"{Url}?data=2026-12-10", $"{Url}?waluta=PLN&data=2026-12-10", $"{Url}?waluta=EU&data=2026-12-10", $"{Url}?waluta=E1R&data=2026-12-10",
            $"{Url}?waluta=EUR&data=2001-12-31", $"{Url}?waluta=EUR&data=2030-01-01", $"{Url}?waluta=EUR&data=2026-12-10&tabela=C", $"{Url}?waluta=EUR&data=nie-data",
        })
        {
            (await api.StatusOfAsync(HttpMethod.Get, zle, owner)).ShouldBe(HttpStatusCode.BadRequest, zle);
        }

        // Odczyt dostępny dla roli tylko-do-odczytu; zapis nie istnieje w API (metody modyfikujące → 405).
        factory.KursyNbp.Dodaj("EUR", TabelaKursow.A, D("2025-03-03"), 4.1m);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?waluta=EUR&data=2025-03-05", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Url, owner, new { })).ShouldBe(HttpStatusCode.MethodNotAllowed);
        (await api.StatusOfAsync(HttpMethod.Delete, Url, owner)).ShouldBe(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task Happy_path_zwraca_ostatni_kurs_przed_dniem_bez_interpretacji_podatkowej_i_korzysta_z_cache()
    {
        var (api, owner, _, other) = await SetupAsync();
        foreach (var (data, kurs) in new[] { ("2024-06-12", 4.30m), ("2024-06-13", 4.3123m), ("2024-06-14", 4.3200m), ("2024-06-17", 4.35m) })
        {
            factory.KursyNbp.Dodaj("USD", TabelaKursow.A, D(data), kurs);
        }

        var przed = factory.KursyNbp.Wywolania;
        var wynik = await api.GetJsonAsync($"{Url}?waluta=usd&data=2024-06-17", owner);
        wynik.GetProperty("waluta").GetString().ShouldBe("USD");
        wynik.GetProperty("tabela").GetString().ShouldBe("A");
        wynik.GetProperty("dataKursu").GetString().ShouldBe("2024-06-14");
        wynik.GetProperty("kurs").GetString()!.AsDec().ShouldBe(4.3200m);
        wynik.GetProperty("zrodlo").GetString().ShouldBe("NBP");
        wynik.GetProperty("dataZapytania").GetString().ShouldBe("2024-06-17");
        wynik.GetProperty("uwaga").GetString()!.ShouldContain("V-12");
        factory.KursyNbp.Wywolania.ShouldBe(przed + 1);

        // Powtórka (także z innej firmy — cache jest globalny): bez ruchu do źródła.
        (await api.GetJsonAsync($"{Url}?waluta=USD&data=2024-06-17&tabela=A", other)).GetProperty("kurs").GetString()!.AsDec().ShouldBe(4.3200m);
        factory.KursyNbp.Wywolania.ShouldBe(przed + 1);

        // Dzień kursu sam nie jest „przed” sobą: zapytanie o 2024-06-14 daje 13.06.
        (await api.GetJsonAsync($"{Url}?waluta=USD&data=2024-06-14", owner)).GetProperty("dataKursu").GetString().ShouldBe("2024-06-13");
    }

    [Fact]
    public async Task Brak_kursu_to_404_a_awaria_zrodla_to_422_bez_zapisu_pokrycia()
    {
        var (api, owner, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?waluta=CHF&data=2024-01-10", owner)).ShouldBe(HttpStatusCode.NotFound);

        factory.KursyNbp.Niedostepne = true;
        try
        {
            using var odpowiedz = await api.SendAsync(HttpMethod.Get, $"{Url}?waluta=SEK&data=2024-01-10", null, owner);
            odpowiedz.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            JsonDocument.Parse(await odpowiedz.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("code").GetString().ShouldBe("kursy.zrodlo_niedostepne");
        }
        finally
        {
            factory.KursyNbp.Niedostepne = false;
        }

        factory.KursyNbp.Dodaj("SEK", TabelaKursow.A, D("2024-01-09"), 0.39m);
        (await api.GetJsonAsync($"{Url}?waluta=SEK&data=2024-01-10", owner)).GetProperty("kurs").GetString()!.AsDec().ShouldBe(0.39m);
    }

    [Fact]
    public async Task Tabela_globalna_rola_aplikacyjna_moze_czytac_i_dopisywac_ale_nie_zmieniac_kursow()
    {
        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IExchangeRateStore>();
        var kurs = new KursWaluty("NOK", TabelaKursow.A, D("2023-05-02"), "84/A/NBP/2023", 0.39m);
        await store.SaveAsync([kurs], "NBP", ("NOK", TabelaKursow.A, D("2023-04-20"), D("2023-05-03")), factory.TimeProvider.GetUtcNow(), TestContext.Current.CancellationToken);
        // Idempotencja: ponowny zapis innej wartości dla tego samego dnia nie nadpisuje opublikowanego kursu.
        await store.SaveAsync([kurs with { Kurs = 9.99m }], "NBP", null, factory.TimeProvider.GetUtcNow(), TestContext.Current.CancellationToken);

        (await store.ListAsync("NOK", TabelaKursow.A, D("2023-04-01"), D("2023-06-01"), TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Kurs.ShouldBe(0.39m);
        (await store.CoversAsync("NOK", TabelaKursow.A, D("2023-04-25"), D("2023-05-01"), TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await store.CoversAsync("NOK", TabelaKursow.A, D("2023-04-01"), D("2023-05-01"), TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await store.CoversAsync("NOK", TabelaKursow.B, D("2023-04-25"), D("2023-05-01"), TestContext.Current.CancellationToken)).ShouldBeFalse();

        await using var app = new NpgsqlConnection(factory.AppConnectionString);
        await app.OpenAsync(TestContext.Current.CancellationToken);
        foreach (var sql in new[] { "UPDATE kursy_walut SET kurs = 1", "DELETE FROM kursy_walut", "DELETE FROM kursy_walut_pokrycie", "UPDATE kursy_walut_pokrycie SET data_do = data_od" })
        {
            await using var write = new NpgsqlCommand(sql, app);
            (await Should.ThrowAsync<PostgresException>(() => write.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501", sql);
        }

        // Constrainty danych: kurs dodatni, tabela A/B.
        await using var zly = new NpgsqlCommand("INSERT INTO kursy_walut (tabela, waluta, data_obowiazywania, numer_tabeli, kurs, zrodlo, pobrano_o) VALUES ('A', 'XXX', '2023-01-02', 'n', 0, 'NBP', now())", app);
        (await Should.ThrowAsync<PostgresException>(() => zly.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task Tabela_kursow_nie_ma_tenant_id_ani_rls_decyzja_w_adr_059()
    {
        await using var owner = new NpgsqlConnection(factory.OwnerConnectionString);
        await owner.OpenAsync(TestContext.Current.CancellationToken);
        await using var cmd = new NpgsqlCommand(
            "SELECT count(*) FILTER (WHERE column_name = 'tenant_id'), (SELECT count(*) FROM pg_class WHERE relname IN ('kursy_walut', 'kursy_walut_pokrycie') AND relrowsecurity) FROM information_schema.columns WHERE table_name IN ('kursy_walut', 'kursy_walut_pokrycie')",
            owner);
        await using var reader = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        reader.GetInt64(0).ShouldBe(0);
        reader.GetInt64(1).ShouldBe(0);
    }
}

internal static class DecimalTestExtensions
{
    public static decimal AsDec(this string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
}
