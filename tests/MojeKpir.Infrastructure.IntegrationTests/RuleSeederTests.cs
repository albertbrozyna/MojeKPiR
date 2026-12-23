using MojeKpir.Domain.Reguly;
using MojeKpir.Infrastructure.Reguly;
using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

public sealed class RuleSeederTests(PgFixture pg) : IClassFixture<PgFixture>
{
    private static readonly System.Reflection.Assembly Infra = typeof(RuleDataSeeder).Assembly;

    private async Task<long> CountAsync(string key)
    {
        await using var connection = new NpgsqlConnection(pg.OwnerConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM reguly_wartosci WHERE klucz = @k", connection);
        command.Parameters.AddWithValue("k", key);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public void Wszystkie_osadzone_pliki_danych_sa_poprawne_i_bez_nakladania()
    {
        var files = RuleDataSeeder.EmbeddedFiles([Infra]);

        files.Count.ShouldBeGreaterThanOrEqualTo(2);
        var all = files.SelectMany(f => RuleFileParser.Parse(f.Json, f.Name)).ToList();
        HistoriaReguly.WalidujBrakNakladania(all).IsSuccess.ShouldBeTrue();
        all.ShouldAllBe(w => !string.IsNullOrWhiteSpace(w.Zrodlo.Akt));
        // Dane bez weryfikacji w źródle pierwotnym muszą mieć status Niezweryfikowana (V-07) — nigdy fałszywie „zweryfikowane”.
        all.Where(w => w.ZweryfikowanoDnia is null).ShouldAllBe(w => w.Status == StatusReguly.Niezweryfikowana);
    }

    [Fact]
    public async Task Wartosci_referencyjne_pierwszych_danych()
    {
        var all = RuleDataSeeder.EmbeddedFiles([Infra]).SelectMany(f => RuleFileParser.Parse(f.Json, f.Name)).ToList();

        var vat = HistoriaReguly.Rozwiaz(all, "vat.stawki", new DateOnly(2026, 1, 1)).Value;
        vat.WartoscJson.ShouldContain("\"23\"");
        vat.WartoscJson.ShouldContain("\"8\"");
        var ue = HistoriaReguly.Rozwiaz(all, "ue.panstwa_czlonkowskie", new DateOnly(2026, 1, 1)).Value;
        System.Text.Json.JsonSerializer.Deserialize<string[]>(ue.WartoscJson)!.Length.ShouldBe(27);
        HistoriaReguly.Rozwiaz(all, "ue.panstwa_czlonkowskie", new DateOnly(2020, 1, 31)).IsFailure.ShouldBeTrue();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Seeder_jest_idempotentny()
    {
        await RuleDataSeeder.SeedAsync(pg.OwnerConnectionString, [Infra], TestContext.Current.CancellationToken);

        var second = await RuleDataSeeder.SeedAsync(pg.OwnerConnectionString, [Infra], TestContext.Current.CancellationToken);

        second.ShouldBe(0);
        (await CountAsync("vat.stawki")).ShouldBe(2);
    }

    [Fact]
    public async Task Zmiana_zweryfikowanego_rekordu_jest_odrzucana_a_niezweryfikowanego_aktualizowana()
    {
        await using (var connection = new NpgsqlConnection(pg.OwnerConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var insert = new NpgsqlCommand("""
                INSERT INTO reguly_wartosci (klucz, obowiazuje_od, wartosc, zrodlo_url, zrodlo_akt, zrodlo_jednostka, zweryfikowano_dnia, status)
                VALUES ('test.zweryfikowana', '2025-01-01', '1', 'u', 'a', 'j', '2026-01-01', 'Zweryfikowana')
                """, connection);
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        const string changed = "[{\"klucz\":\"test.zweryfikowana\",\"wartosc\":2,\"obowiazujeOd\":\"2025-01-01\",\"zrodlo\":{\"url\":\"u\",\"akt\":\"a\",\"jednostka\":\"j\"},\"status\":\"Niezweryfikowana\"}]";
        var error = await Should.ThrowAsync<InvalidOperationException>(() => RuleDataSeeder.SeedFilesAsync(pg.OwnerConnectionString, [("plik.json", changed)], TestContext.Current.CancellationToken));
        error.Message.ShouldContain("nowy rekord");

        // Niezweryfikowany rekord można zaktualizować plikiem.
        const string draft = "[{\"klucz\":\"test.robocza\",\"wartosc\":1,\"obowiazujeOd\":\"2025-01-01\",\"zrodlo\":{\"url\":\"u\",\"akt\":\"a\",\"jednostka\":\"j\"},\"status\":\"Niezweryfikowana\"}]";
        var edited = draft.Replace("\"wartosc\":1", "\"wartosc\":5", StringComparison.Ordinal);
        (await RuleDataSeeder.SeedFilesAsync(pg.OwnerConnectionString, [("plik.json", draft)], TestContext.Current.CancellationToken)).ShouldBe(1);
        (await RuleDataSeeder.SeedFilesAsync(pg.OwnerConnectionString, [("plik.json", edited)], TestContext.Current.CancellationToken)).ShouldBe(1);
        (await RuleDataSeeder.SeedFilesAsync(pg.OwnerConnectionString, [("plik.json", edited)], TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task Nowa_stawka_zamyka_zweryfikowany_przedzial_bezterminowy()
    {
        static string Rekord(string wartosc, string od, string? @do) =>
            $$"""{"klucz":"test.zamykana","wartosc":{{wartosc}},"obowiazujeOd":"{{od}}","obowiazujeDo":{{(@do is null ? "null" : $"\"{@do}\"")}},"zrodlo":{"url":"u","akt":"a","jednostka":"j"},"zweryfikowanoDnia":"2026-01-01","status":"Zweryfikowana"}""";
        Task<int> SeedAsync(string json) => RuleDataSeeder.SeedFilesAsync(pg.OwnerConnectionString, [("plik.json", $"[{json}]")], TestContext.Current.CancellationToken);

        (await SeedAsync(Rekord("9.25", "2026-03-05", null))).ShouldBe(1);

        // Kolejność w pliku nie ma znaczenia: stary przedział zamyka się przed dodaniem nowego.
        var poZmianie = $"{Rekord("9", "2027-01-07", null)},{Rekord("9.25", "2026-03-05", "2027-01-06")}";
        (await SeedAsync(poZmianie)).ShouldBe(2);
        (await SeedAsync(poZmianie)).ShouldBe(0);

        // Przy zamykaniu nie da się przemycić innej wartości ani otworzyć przedziału z powrotem.
        await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync(Rekord("8", "2027-01-07", "2027-06-30")));
        await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync(Rekord("9.25", "2026-03-05", null)));
    }

    [Fact]
    public async Task Baza_nie_dopuszcza_nakladania_przedzialow_a_aplikacja_nie_moze_zapisywac_regul()
    {
        await using var owner = new NpgsqlConnection(pg.OwnerConnectionString);
        await owner.OpenAsync(TestContext.Current.CancellationToken);
        async Task InsertAsync(string from, string? to)
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO reguly_wartosci (klucz, obowiazuje_od, obowiazuje_do, wartosc, zrodlo_url, zrodlo_akt, zrodlo_jednostka, status) VALUES ('test.nakladanie', @f, @t, '1', 'u', 'a', 'j', 'Niezweryfikowana')", owner);
            command.Parameters.AddWithValue("f", DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("t", to is null ? DBNull.Value : DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture));
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await InsertAsync("2025-01-01", "2025-12-31");
        var ex = await Should.ThrowAsync<PostgresException>(() => InsertAsync("2025-06-01", null));
        ex.SqlState.ShouldBe(PostgresErrorCodes.ExclusionViolation);
        await InsertAsync("2026-01-01", null);

        await using var app = new NpgsqlConnection(pg.AppConnectionString);
        await app.OpenAsync(TestContext.Current.CancellationToken);
        await using var read = new NpgsqlCommand("SELECT count(*) FROM reguly_wartosci", app);
        ((long)(await read.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBeGreaterThan(0);
        foreach (var sql in new[] { "DELETE FROM reguly_wartosci", "UPDATE reguly_wartosci SET status = 'Zweryfikowana'" })
        {
            await using var write = new NpgsqlCommand(sql, app);
            (await Should.ThrowAsync<PostgresException>(() => write.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501");
        }
    }
}
