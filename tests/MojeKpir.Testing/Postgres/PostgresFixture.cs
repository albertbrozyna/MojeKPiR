using Microsoft.EntityFrameworkCore;
using MojeKpir.Infrastructure.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MojeKpir.Testing.Postgres;

/// <summary>
/// Świeża baza PostgreSQL na klasę testową: role jak w docker/postgres/init/01-roles.sh, migracje jako owner, połączenie aplikacji jako rola app.
/// Serwer: zmienna <c>MOJEKPIR_TEST_PG</c> (connection string administratora) albo Testcontainers (<c>postgres:17.12-alpine</c>).
/// Na wspólnym serwerze migracje wykonują się raz do bazy-szablonu (klucz: wersja assembly Infrastructure), a każda klasa dostaje jej klon —
/// dane i schemat pozostają izolowane, znika tylko powtarzanie migracji.
/// </summary>
public class PostgresFixture
{
    private const string OwnerPassword = "owner_test_pw";
    private const string AppPassword = "app_test_pw";
    private const string TemplatePrefix = "mojekpir_tpl_";
    private const long TemplateLock = 0x4D4B5F54504C;

    private PostgreSqlContainer? _container;
    private NpgsqlConnectionStringBuilder _admin = new();
    private string _database = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    public string OwnerConnectionString { get; private set; } = string.Empty;

    /// <summary>Administrator serwera w bazie testowej — czyta wiersze wszystkich firm mimo RLS (kontrole po testach).</summary>
    public string AdminConnectionString => new NpgsqlConnectionStringBuilder(_admin.ConnectionString) { Database = _database }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable("MOJEKPIR_TEST_PG");
        if (string.IsNullOrWhiteSpace(external))
        {
            _container = new PostgreSqlBuilder("postgres:17.12-alpine").Build();
            await _container.StartAsync();
            external = _container.GetConnectionString();
        }

        _admin = new NpgsqlConnectionStringBuilder(external) { Database = "postgres", Pooling = false };
        _database = "mojekpir_test_" + Guid.CreateVersion7().ToString("N");

        await using (var connection = new NpgsqlConnection(_admin.ConnectionString))
        {
            await connection.OpenAsync();
            await ExecuteAsync(connection, $"""
                DO $$ BEGIN
                  -- Fixture startują równolegle: na świeżym klastrze bez blokady dwie tworzyłyby tę samą rolę.
                  PERFORM pg_advisory_xact_lock(hashtextextended('mojekpir_test_roles', 0));
                  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_owner') THEN
                    CREATE ROLE mojekpir_owner LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{OwnerPassword}';
                  END IF;
                  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    CREATE ROLE mojekpir_app LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD '{AppPassword}';
                  END IF;
                END $$;
                """);
            if (_container is null)
            {
                await CloneFromTemplateAsync(connection);
            }
            else
            {
                await ExecuteAsync(connection, $"CREATE DATABASE \"{_database}\" OWNER mojekpir_owner");
            }

            await ExecuteAsync(connection, $"GRANT CONNECT ON DATABASE \"{_database}\" TO mojekpir_app");
        }

        OwnerConnectionString = Build("mojekpir_owner", OwnerPassword);
        AppConnectionString = Build("mojekpir_app", AppPassword);
        if (_container is not null)
        {
            await MigrateAsync(OwnerConnectionString);
        }
    }

    /// <summary>Klon szablonu pod blokadą doradczą — klasy i procesy testowe działają równolegle na jednym serwerze.</summary>
    private async Task CloneFromTemplateAsync(NpgsqlConnection connection)
    {
        var template = TemplatePrefix + typeof(AppDbContext).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        await ExecuteAsync(connection, $"SELECT pg_advisory_lock({TemplateLock})");
        try
        {
            if (!await ExistsAsync(connection, template))
            {
                // Migracja pod nazwą roboczą: przerwany przebieg nie zostawia niepełnego szablonu.
                var robocza = template + "_new";
                await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS \"{robocza}\" WITH (FORCE)");
                await ExecuteAsync(connection, $"CREATE DATABASE \"{robocza}\" OWNER mojekpir_owner");
                await MigrateAsync(new NpgsqlConnectionStringBuilder(_admin.ConnectionString)
                {
                    Database = robocza,
                    Username = "mojekpir_owner",
                    Password = OwnerPassword,
                    Pooling = false,
                }.ConnectionString);
                await ExecuteAsync(connection, $"ALTER DATABASE \"{robocza}\" RENAME TO \"{template}\"");
            }

            await ExecuteAsync(connection, $"CREATE DATABASE \"{_database}\" OWNER mojekpir_owner TEMPLATE \"{template}\"");
        }
        finally
        {
            await ExecuteAsync(connection, $"SELECT pg_advisory_unlock({TemplateLock})");
        }
    }

    private static async Task<bool> ExistsAsync(NpgsqlConnection connection, string database)
    {
        await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @n)", connection);
        command.Parameters.AddWithValue("n", database);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task MigrateAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options;
        await using var db = new AppDbContext(options, new ModelAssemblies([typeof(AppDbContext).Assembly]));
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_database.Length > 0)
        {
            await using var connection = new NpgsqlConnection(_admin.ConnectionString);
            await connection.OpenAsync();
            await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>Wykonuje SQL jako owner (np. tabele testowe).</summary>
    public async Task ExecuteAsOwnerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(OwnerConnectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, sql);
    }

    private string Build(string user, string password) =>
        new NpgsqlConnectionStringBuilder(_admin.ConnectionString) { Database = _database, Username = user, Password = password, Pooling = true }.ConnectionString;

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
