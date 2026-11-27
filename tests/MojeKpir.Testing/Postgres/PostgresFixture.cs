using Microsoft.EntityFrameworkCore;
using MojeKpir.Infrastructure.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MojeKpir.Testing.Postgres;

/// <summary>
/// Świeża baza PostgreSQL na klasę testową: role jak w docker/postgres/init/01-roles.sh, migracje jako owner, połączenie aplikacji jako rola app.
/// Serwer: zmienna <c>MOJEKPIR_TEST_PG</c> (connection string administratora) albo Testcontainers (<c>postgres:17.12-alpine</c>).
/// </summary>
public class PostgresFixture
{
    private const string OwnerPassword = "owner_test_pw";
    private const string AppPassword = "app_test_pw";

    private PostgreSqlContainer? _container;
    private NpgsqlConnectionStringBuilder _admin = new();
    private string _database = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    public string OwnerConnectionString { get; private set; } = string.Empty;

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
                  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_owner') THEN
                    CREATE ROLE mojekpir_owner LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{OwnerPassword}';
                  END IF;
                  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    CREATE ROLE mojekpir_app LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD '{AppPassword}';
                  END IF;
                END $$;
                """);
            await ExecuteAsync(connection, $"CREATE DATABASE \"{_database}\" OWNER mojekpir_owner");
            await ExecuteAsync(connection, $"GRANT CONNECT ON DATABASE \"{_database}\" TO mojekpir_app");
        }

        OwnerConnectionString = Build("mojekpir_owner", OwnerPassword);
        AppConnectionString = Build("mojekpir_app", AppPassword);

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(OwnerConnectionString).UseSnakeCaseNamingConvention().Options;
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
