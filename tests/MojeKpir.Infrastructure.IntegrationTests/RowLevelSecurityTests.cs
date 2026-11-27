using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>Trzecia warstwa izolacji (RLS) testowana surowym SQL jako rola aplikacyjna — bez EF i bez filtrów aplikacji.</summary>
public sealed class RowLevelSecurityTests(PgFixture pg) : IClassFixture<PgFixture>
{
    private readonly Guid _tenantA = Guid.CreateVersion7();
    private readonly Guid _tenantB = Guid.CreateVersion7();

    private async Task<NpgsqlConnection> OpenAppAsync(Guid? tenant, Guid? user = null)
    {
        var connection = new NpgsqlConnection(pg.AppConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false), set_config('app.current_user', @u, false)", connection);
        command.Parameters.AddWithValue("t", tenant?.ToString() ?? string.Empty);
        command.Parameters.AddWithValue("u", user?.ToString() ?? string.Empty);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private static async Task InsertRoleAsync(NpgsqlConnection connection, Guid tenant, string name)
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO role (id, tenant_id, nazwa, uprawnienia) VALUES (@id, @t, @n, ARRAY[]::text[])", connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("t", tenant);
        command.Parameters.AddWithValue("n", name);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<long> CountRolesAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT count(*) FROM role", connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task Tenant_widzi_tylko_swoje_wiersze_i_nie_wstawi_cudzego()
    {
        await using (var a = await OpenAppAsync(_tenantA))
        {
            await InsertRoleAsync(a, _tenantA, "rls-a");
        }

        await using (var b = await OpenAppAsync(_tenantB))
        {
            await InsertRoleAsync(b, _tenantB, "rls-b");
            (await CountRolesAsync(b)).ShouldBe(1);

            var ex = await Should.ThrowAsync<PostgresException>(() => InsertRoleAsync(b, _tenantA, "podstawiony"));
            ex.SqlState.ShouldBe("42501");

            await using var update = new NpgsqlCommand("UPDATE role SET nazwa = 'hack' WHERE tenant_id = @a", b);
            update.Parameters.AddWithValue("a", _tenantA);
            (await update.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

            await using var delete = new NpgsqlCommand("DELETE FROM role WHERE tenant_id = @a", b);
            delete.Parameters.AddWithValue("a", _tenantA);
            (await delete.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        }

        await using var a2 = await OpenAppAsync(_tenantA);
        (await CountRolesAsync(a2)).ShouldBe(1);
    }

    [Fact]
    public async Task Bez_ustawionego_tenanta_zapytanie_zwraca_zero_wierszy_i_zapis_jest_odrzucony()
    {
        await using (var a = await OpenAppAsync(_tenantA))
        {
            await InsertRoleAsync(a, _tenantA, "rls-bez-kontekstu");
        }

        await using var none = await OpenAppAsync(null);
        (await CountRolesAsync(none)).ShouldBe(0);
        var ex = await Should.ThrowAsync<PostgresException>(() => InsertRoleAsync(none, _tenantA, "x"));
        ex.SqlState.ShouldBe("42501");
    }

    [Fact]
    public async Task Pula_polaczen_nie_przenosi_kontekstu_tenanta()
    {
        await using (var first = await OpenAppAsync(_tenantA))
        {
            await InsertRoleAsync(first, _tenantA, "rls-pula");
        }

        await using var second = new NpgsqlConnection(pg.AppConnectionString);
        await second.OpenAsync(TestContext.Current.CancellationToken);
        (await CountRolesAsync(second)).ShouldBe(0);
        await using var command = new NpgsqlCommand("SELECT coalesce(current_setting('app.current_tenant', true), '')", second);
        ((string)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBeEmpty();
    }

    [Fact]
    public async Task Czlonkostwa_sa_czytelne_dla_wlasciciela_wiersza_bez_tenanta_ale_zapis_wymaga_tenanta()
    {
        var user = Guid.CreateVersion7();
        await using (var a = await OpenAppAsync(_tenantA, user))
        {
            await using var insert = new NpgsqlCommand(
                "INSERT INTO czlonkostwa (id, tenant_id, user_id, status, dolaczono_o, role_ids) VALUES (@id, @t, @u, 'Aktywne', now(), ARRAY[]::uuid[])", a);
            insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insert.Parameters.AddWithValue("t", _tenantA);
            insert.Parameters.AddWithValue("u", user);
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using var byUser = await OpenAppAsync(null, user);
        await using var read = new NpgsqlCommand("SELECT count(*) FROM czlonkostwa WHERE user_id = @u", byUser);
        read.Parameters.AddWithValue("u", user);
        ((long)(await read.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(1);

        await using var stranger = await OpenAppAsync(_tenantB, Guid.CreateVersion7());
        await using var readAsStranger = new NpgsqlCommand("SELECT count(*) FROM czlonkostwa WHERE user_id = @u", stranger);
        readAsStranger.Parameters.AddWithValue("u", user);
        ((long)(await readAsStranger.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBe(0);
    }

    /// <summary>Test dla wszystkich przyszłych migracji: każda tabela z kolumną tenant_id ma włączone i wymuszone RLS oraz politykę.</summary>
    [Fact]
    public async Task Kazda_tabela_z_tenant_id_ma_wymuszone_RLS_i_polityke()
    {
        await using var connection = new NpgsqlConnection(pg.OwnerConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   (SELECT count(*) FROM pg_policies p WHERE p.tablename = c.relname AND p.schemaname = 'public') AS policies
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
            WHERE c.relkind = 'r'
              AND EXISTS (SELECT 1 FROM information_schema.columns col
                          WHERE col.table_schema = 'public' AND col.table_name = c.relname AND col.column_name = 'tenant_id')
            """, connection);
        var violations = new List<string>();
        var tables = 0;
        await using (var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                tables++;
                var name = reader.GetString(0);
                if (name == "outbox_messages")
                {
                    continue; // tabela systemowa (ADR-015): tenant_id jest tylko metadaną routingu zdarzeń
                }

                if (!reader.GetBoolean(1) || !reader.GetBoolean(2) || reader.GetInt64(3) == 0)
                {
                    violations.Add(name);
                }
            }
        }

        tables.ShouldBeGreaterThan(1);
        violations.ShouldBeEmpty();
    }
}
