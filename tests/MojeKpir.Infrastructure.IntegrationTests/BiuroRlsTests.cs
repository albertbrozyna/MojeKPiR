using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>RLS i trigger zgód modułu Biuro (ADR-063) testowane surowym SQL jako rola aplikacyjna — bez EF i bez logiki aplikacji.</summary>
public sealed class BiuroRlsTests(PgFixture pg) : IClassFixture<PgFixture>
{
    private async Task<NpgsqlConnection> OpenAsync(Guid? user, Guid? tenant = null, IEnumerable<Guid>? biura = null, string? zaproszenieHash = null, Guid? nowe = null)
    {
        var connection = new NpgsqlConnection(pg.AppConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.current_tenant', @t, false), set_config('app.current_user', @u, false), set_config('app.current_biura', @b, false), set_config('app.biuro_zaproszenie_hash', @h, false), set_config('app.biuro_nowe', @n, false)", connection);
        command.Parameters.AddWithValue("t", tenant?.ToString() ?? string.Empty);
        command.Parameters.AddWithValue("u", user?.ToString() ?? string.Empty);
        command.Parameters.AddWithValue("b", string.Join(',', biura ?? []));
        command.Parameters.AddWithValue("h", zaproszenieHash ?? string.Empty);
        command.Parameters.AddWithValue("n", nowe?.ToString() ?? string.Empty);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private static async Task<long> CountAsync(NpgsqlConnection c, string table)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", c);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<int> ExecAsync(NpgsqlConnection c, string sql, params (string Name, object? Value)[] args)
    {
        await using var command = new NpgsqlCommand(sql, c);
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private const string InsertBiuro = "INSERT INTO biura (id, nazwa, status, utworzono_przez, utworzono_o) VALUES (@id, 'B', 'Aktywne', @u, now()) RETURNING xmin";

    private static async Task CreateOfficeAsync(NpgsqlConnection c, Guid id, Guid user)
    {
        await using var command = new NpgsqlCommand(InsertBiuro, c);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("u", user);
        await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private static Task<int> AddMemberAsync(NpgsqlConnection c, Guid office, Guid user) => ExecAsync(c,
        "INSERT INTO biuro_czlonkowie (id, biuro_id, user_id, rola, status, dolaczono_o, grupy_ids) VALUES (@id, @b, @u, 'Wlasciciel', 'Aktywny', now(), ARRAY[]::uuid[])",
        ("id", Guid.CreateVersion7()), ("b", office), ("u", user));

    [Fact]
    public async Task Tworca_zapisze_biuro_tylko_ze_zmienna_nowego_biura_i_wylacznie_na_swoje_nazwisko()
    {
        var user = Guid.CreateVersion7();
        var office = Guid.CreateVersion7();

        await using (var c = await OpenAsync(user))
        {
            (await Should.ThrowAsync<PostgresException>(() => CreateOfficeAsync(c, office, user))).SqlState.ShouldBe("42501");
        }

        await using (var c = await OpenAsync(user, nowe: office))
        {
            await Should.NotThrowAsync(() => CreateOfficeAsync(c, office, user));
            await Should.NotThrowAsync(() => AddMemberAsync(c, office, user));
            (await Should.ThrowAsync<PostgresException>(() => CreateOfficeAsync(c, office, Guid.CreateVersion7()))).SqlState.ShouldBe("42501");
        }

        await using var other = await OpenAsync(Guid.CreateVersion7(), nowe: office);
        (await Should.ThrowAsync<PostgresException>(() => AddMemberAsync(other, office, Guid.CreateVersion7()))).SqlState.ShouldBe("42501");
    }

    [Fact]
    public async Task Biura_i_czlonkowie_sa_widoczni_tylko_dla_aktywnych_czlonkow_biura()
    {
        var userA = Guid.CreateVersion7();
        var userB = Guid.CreateVersion7();
        var officeA = Guid.CreateVersion7();
        var officeB = Guid.CreateVersion7();
        await using (var c = await OpenAsync(userA, nowe: officeA))
        {
            await CreateOfficeAsync(c, officeA, userA);
            await AddMemberAsync(c, officeA, userA);
        }

        await using (var c = await OpenAsync(userB, nowe: officeB))
        {
            await CreateOfficeAsync(c, officeB, userB);
            await AddMemberAsync(c, officeB, userB);
        }

        await using var a = await OpenAsync(userA, biura: [officeA]);
        (await CountAsync(a, "biura")).ShouldBe(1);
        (await CountAsync(a, "biuro_czlonkowie")).ShouldBe(1);
        (await ExecAsync(a, "UPDATE biura SET nazwa = 'hack' WHERE id = @id", ("id", officeB))).ShouldBe(0);
        (await ExecAsync(a, "DELETE FROM biuro_czlonkowie WHERE biuro_id = @id", ("id", officeB))).ShouldBe(0);
        (await Should.ThrowAsync<PostgresException>(() => AddMemberAsync(a, officeB, userA))).SqlState.ShouldBe("42501");

        await using var nobody = await OpenAsync(Guid.CreateVersion7());
        (await CountAsync(nobody, "biura")).ShouldBe(0);
        (await CountAsync(nobody, "biuro_czlonkowie")).ShouldBe(0);
    }

    [Fact]
    public async Task Zaproszenie_odslania_sie_i_pozwala_dolaczyc_tylko_z_hashem_tokenu()
    {
        var owner = Guid.CreateVersion7();
        var office = Guid.CreateVersion7();
        var invited = Guid.CreateVersion7();
        var hash = Convert.ToHexString(Guid.CreateVersion7().ToByteArray());
        await using (var c = await OpenAsync(owner, nowe: office))
        {
            await CreateOfficeAsync(c, office, owner);
            await AddMemberAsync(c, office, owner);
        }

        await using (var c = await OpenAsync(owner, biura: [office]))
        {
            await ExecAsync(c,
                "INSERT INTO biuro_zaproszenia (id, biuro_id, email, rola, token_hash, wygasa_o, status, zaproszono_przez, utworzono_o, grupy_ids) VALUES (@id, @b, 'x@example.test', 'Operator', @h, now() + interval '1 day', 'Oczekujace', @u, now(), ARRAY[]::uuid[])",
                ("id", Guid.CreateVersion7()), ("b", office), ("h", hash), ("u", owner));
        }

        await using (var c = await OpenAsync(invited))
        {
            (await CountAsync(c, "biuro_zaproszenia")).ShouldBe(0);
            (await Should.ThrowAsync<PostgresException>(() => AddMemberAsync(c, office, invited))).SqlState.ShouldBe("42501");
        }

        await using (var c = await OpenAsync(invited, zaproszenieHash: hash))
        {
            (await CountAsync(c, "biuro_zaproszenia")).ShouldBe(1);
            await Should.NotThrowAsync(() => AddMemberAsync(c, office, invited));
            (await Should.ThrowAsync<PostgresException>(() => AddMemberAsync(c, office, Guid.CreateVersion7()))).SqlState.ShouldBe("42501");
        }
    }

    private static Task<int> InsertLinkAsync(NpgsqlConnection c, Guid id, Guid office, Guid tenant, string strona, bool zgodaKlienta, bool zgodaBiura, string status) => ExecAsync(c,
        "INSERT INTO biuro_powiazania (id, biuro_id, tenant_id, biuro_nazwa, status, zainicjowal_strona, zainicjowal_user, zgoda_klienta_o, zgoda_biura_o, utworzono_o, dozwolone_role) " +
        "VALUES (@id, @b, @t, 'B', @s, @st, @u, CASE WHEN @zk THEN now() END, CASE WHEN @zb THEN now() END, now(), '[]'::jsonb)",
        ("id", id), ("b", office), ("t", tenant), ("s", status), ("st", strona), ("u", Guid.CreateVersion7()), ("zk", zgodaKlienta), ("zb", zgodaBiura));

    [Fact]
    public async Task Powiazanie_widza_tylko_firma_i_biuro_ktorych_dotyczy()
    {
        var office = Guid.CreateVersion7();
        var otherOffice = Guid.CreateVersion7();
        var tenant = Guid.CreateVersion7();
        var otherTenant = Guid.CreateVersion7();
        var link = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();

        await using (var t = await OpenAsync(user, tenant))
        {
            await InsertLinkAsync(t, link, office, tenant, "Klient", true, false, "ZaproszoneBiuro");
            (await Should.ThrowAsync<PostgresException>(() => InsertLinkAsync(t, Guid.CreateVersion7(), office, otherTenant, "Klient", true, false, "ZaproszoneBiuro"))).SqlState.ShouldBe("42501");
        }

        await using (var o = await OpenAsync(user, biura: [office]))
        {
            (await CountAsync(o, "biuro_powiazania")).ShouldBe(1);
        }

        await using (var o = await OpenAsync(user, biura: [otherOffice]))
        {
            (await CountAsync(o, "biuro_powiazania")).ShouldBe(0);
            (await ExecAsync(o, "UPDATE biuro_powiazania SET status = 'Odwolane' WHERE id = @id", ("id", link))).ShouldBe(0);
        }

        await using (var t = await OpenAsync(user, otherTenant))
        {
            (await CountAsync(t, "biuro_powiazania")).ShouldBe(0);
            (await ExecAsync(t, "UPDATE biuro_powiazania SET status = 'Odwolane' WHERE id = @id", ("id", link))).ShouldBe(0);
        }

        await using var anonymous = await OpenAsync(null);
        (await CountAsync(anonymous, "biuro_powiazania")).ShouldBe(0);
    }

    [Fact]
    public async Task Trigger_zgod_wymusza_kto_i_kiedy_moze_wyrazic_zgode()
    {
        var office = Guid.CreateVersion7();
        var tenant = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();

        // Biuro nie może wystawić zgody klienta ani utworzyć powiązania już aktywnego.
        await using (var o = await OpenAsync(user, biura: [office]))
        {
            (await Should.ThrowAsync<PostgresException>(() => InsertLinkAsync(o, Guid.CreateVersion7(), office, tenant, "Biuro", true, true, "Aktywne"))).SqlState.ShouldBe("42501");
            (await Should.ThrowAsync<PostgresException>(() => InsertLinkAsync(o, Guid.CreateVersion7(), office, tenant, "Biuro", true, false, "Zadane"))).SqlState.ShouldBe("42501");
        }

        // Firma nie może wystawić zgody biura.
        await using (var t = await OpenAsync(user, tenant))
        {
            (await Should.ThrowAsync<PostgresException>(() => InsertLinkAsync(t, Guid.CreateVersion7(), office, tenant, "Klient", true, true, "Aktywne"))).SqlState.ShouldBe("42501");
        }

        var link = Guid.CreateVersion7();
        await using (var t = await OpenAsync(user, tenant))
        {
            await InsertLinkAsync(t, link, office, tenant, "Klient", true, false, "ZaproszoneBiuro");
            // Aktywne bez zgody biura — odrzucone; własna zgoda biura — odrzucona.
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(t, "UPDATE biuro_powiazania SET status = 'Aktywne' WHERE id = @id", ("id", link)))).SqlState.ShouldBe("42501");
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(t, "UPDATE biuro_powiazania SET zgoda_biura_o = now(), status = 'Aktywne' WHERE id = @id", ("id", link)))).SqlState.ShouldBe("42501");
        }

        await using (var o = await OpenAsync(user, biura: [office]))
        {
            // Biuro nie zmieni sufitu ról ani zgody klienta.
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(o, "UPDATE biuro_powiazania SET dozwolone_role = '[{\"a\":1}]'::jsonb WHERE id = @id", ("id", link)))).SqlState.ShouldBe("42501");
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(o, "UPDATE biuro_powiazania SET zgoda_klienta_o = NULL WHERE id = @id", ("id", link)))).SqlState.ShouldBe("42501");
            (await ExecAsync(o, "UPDATE biuro_powiazania SET zgoda_biura_o = now(), status = 'Aktywne' WHERE id = @id", ("id", link))).ShouldBe(1);
        }

        await using (var t = await OpenAsync(user, tenant))
        {
            // Tożsamość niezmienna; odwołanie przez firmę możliwe, wskrzeszenie nie.
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(t, "UPDATE biuro_powiazania SET biuro_id = @b WHERE id = @id", ("id", link), ("b", Guid.CreateVersion7())))).SqlState.ShouldBe("42501");
            (await ExecAsync(t, "UPDATE biuro_powiazania SET status = 'Odwolane', odwolano_o = now(), odwolal_strona = 'Klient' WHERE id = @id", ("id", link))).ShouldBe(1);
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(t, "UPDATE biuro_powiazania SET status = 'Aktywne', odwolano_o = NULL WHERE id = @id", ("id", link)))).SqlState.ShouldBe("42501");
        }
    }

    [Fact]
    public async Task Macierz_dostepu_czyta_firma_i_biuro_a_zapisuje_tylko_biuro()
    {
        var office = Guid.CreateVersion7();
        var tenant = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        const string insert = "INSERT INTO biuro_dostepy (id, biuro_id, tenant_id, powiazanie_id, podmiot_typ, podmiot_id, rola_id, przyznal_user, przyznano_o) VALUES (@id, @b, @t, @p, 'Osoba', @s, @r, @u, now())";
        (string, object?)[] Args(Guid b) => [("id", Guid.CreateVersion7()), ("b", b), ("t", tenant), ("p", Guid.CreateVersion7()), ("s", Guid.CreateVersion7()), ("r", Guid.CreateVersion7()), ("u", user)];

        await using (var t = await OpenAsync(user, tenant))
        {
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(t, insert, Args(office)))).SqlState.ShouldBe("42501");
        }

        await using (var o = await OpenAsync(user, biura: [office]))
        {
            (await ExecAsync(o, insert, Args(office))).ShouldBe(1);
            (await Should.ThrowAsync<PostgresException>(() => ExecAsync(o, insert, Args(Guid.CreateVersion7())))).SqlState.ShouldBe("42501");
        }

        await using (var t = await OpenAsync(user, tenant))
        {
            (await CountAsync(t, "biuro_dostepy")).ShouldBe(1);
            (await ExecAsync(t, "DELETE FROM biuro_dostepy")).ShouldBe(0);
        }

        await using var foreign = await OpenAsync(user, Guid.CreateVersion7(), [Guid.CreateVersion7()]);
        (await CountAsync(foreign, "biuro_dostepy")).ShouldBe(0);
    }
}
