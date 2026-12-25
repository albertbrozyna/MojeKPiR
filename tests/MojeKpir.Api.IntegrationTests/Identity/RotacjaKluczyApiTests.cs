using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Security.Jobs;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests.Identity;

/// <summary>Rotacja KEK i DEK przez API administratora oraz jej dokończenie zadaniem w tle.</summary>
public sealed class RotacjaKluczyApiTests(AdminTests.AdminFactory factory) : IClassFixture<AdminTests.AdminFactory>
{
    private const string Uniewaznienie = "/api/v1/admin/klucze/uniewaznienie-instancji";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tylko_administrator_instancji_rotuje_klucze_a_dane_firm_przechodza_na_nowy_klucz()
    {
        var api = new AuthApi(factory);
        var admin = await api.RegisterAndLoginAsync("root@example.test");
        var user = await api.RegisterAndLoginAsync();
        var (tenant, token) = await api.CreateFirmAsync(user.AccessToken, "Rotacja");
        using (var rachunek = await api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874" }, token))
        {
            rachunek.StatusCode.ShouldBe(HttpStatusCode.Created, await rachunek.Content.ReadAsStringAsync(Ct));
        }

        foreach (var (trasa, tresc) in new (string, object)[] { ("/api/v1/admin/klucze/rotacja-kek", new { rotujDek = true }), ("/api/v1/admin/klucze/rotacja-dek", new { tenantId = tenant }), (Uniewaznienie, new { }) })
        {
            (await api.StatusOfAsync(HttpMethod.Post, trasa, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
            using var odmowa = await api.PostAsync(trasa, tresc, token);
            odmowa.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await StanAsync(tenant)).ShouldBe([(1, 1, "Aktywny")]);

        using (var rotacja = await api.PostAsync("/api/v1/admin/klucze/rotacja-kek", new { rotujDek = true }, admin.AccessToken))
        {
            rotacja.StatusCode.ShouldBe(HttpStatusCode.OK, await rotacja.Content.ReadAsStringAsync(Ct));
            (await rotacja.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetInt32().ShouldBe(2);
        }

        (await StanAsync(tenant)).ShouldBe([(1, 1, "Wycofywany"), (2, 2, "Aktywny")]);
        (await DokonczAsync()).ShouldBeGreaterThan(0);
        (await StanAsync(tenant)).ShouldBe([(1, 2, "Wycofywany"), (2, 2, "Aktywny")]);
        (await SzyfrogramAsync(tenant)).ShouldStartWith("v1.2.");

        // Skutek unieważnienia (JWT, KEK) sprawdza RotacjaKluczyTests: zegar tej fabryki stoi przed utworzeniem kluczy Data Protection.
        (await api.StatusOfAsync(HttpMethod.Post, Uniewaznienie, admin.AccessToken)).ShouldBe(HttpStatusCode.NoContent);

        // Drugi przebieg nie ma już nic do zrobienia; rotacja zamyka się dopiero, gdy pamięć kluczy w innych instancjach na pewno wygasła.
        (await DokonczAsync()).ShouldBe(0);
        (await StanAsync(tenant))[0].Status.ShouldBe("Wycofywany");
        factory.TimeProvider.Advance(TimeSpan.FromHours(1));
        (await DokonczAsync()).ShouldBe(0);
        (await StanAsync(tenant)).ShouldBe([(1, 2, "Wycofany"), (2, 2, "Aktywny")]);
    }

    private async Task<int> DokonczAsync()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ReencryptionRunner>().RunPendingAsync(100, Ct);
    }

    private async Task<List<(int Dek, int Kek, string Status)>> StanAsync(Guid tenant)
    {
        await using var db = await OtworzAsync(tenant);
        await using var command = new NpgsqlCommand("SELECT wersja, kek_wersja, status FROM encryption_keys WHERE tenant_id IS NOT NULL ORDER BY wersja", db);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var wynik = new List<(int, int, string)>();
        while (await reader.ReadAsync(Ct))
        {
            wynik.Add((reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2)));
        }

        return wynik;
    }

    private async Task<string> SzyfrogramAsync(Guid tenant)
    {
        await using var db = await OtworzAsync(tenant);
        await using var command = new NpgsqlCommand("SELECT iban_zaszyfrowany FROM firma_rachunki", db);
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }

    private async Task<NpgsqlConnection> OtworzAsync(Guid tenant)
    {
        var db = new NpgsqlConnection(factory.AppConnectionString);
        await db.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"SELECT set_config('app.current_tenant', '{tenant}', false)", db);
        await command.ExecuteNonQueryAsync(Ct);
        return db;
    }
}
