using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Infrastructure.Persistence;
using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

public sealed class MigrationTests(PgFixture pg) : IClassFixture<PgFixture>
{
    private AppDbContext CreateOwnerContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(pg.OwnerConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options, new ModelAssemblies([typeof(AppDbContext).Assembly]));
    }

    [Fact]
    public async Task Up_was_applied_cleanly_and_down_removes_everything_without_errors()
    {
        await using var db = CreateOwnerContext();

        // Up (PostgresFixture.InitializeAsync już zmigrował) — tu tylko potwierdzamy brak oczekujących migracji.
        (await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();

        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await Should.NotThrowAsync(() => migrator.MigrateAsync("0", TestContext.Current.CancellationToken));

        await using var connection = new NpgsqlConnection(pg.OwnerConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND lower(table_name) <> '__efmigrationshistory'", connection);
        var remaining = (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        if (remaining != 0)
        {
            await using var listCmd = new NpgsqlCommand(
                "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND lower(table_name) <> '__efmigrationshistory'", connection);
            await using var reader = await listCmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            var names = new List<string>();
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                names.Add(reader.GetString(0));
            }

            remaining.ShouldBe(0L, string.Join(",", names));
        }

        // Przywróć schemat dla kolejnych testów w tej klasie fixture.
        await migrator.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task App_role_has_no_bypassrls_and_no_create_on_schema()
    {
        await using var connection = new NpgsqlConnection(pg.OwnerConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        await using (var roleCmd = new NpgsqlCommand("SELECT rolbypassrls FROM pg_roles WHERE rolname = 'mojekpir_app'", connection))
        {
            ((bool)(await roleCmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBeFalse();
        }

        await using var createCmd = new NpgsqlCommand(
            "SELECT has_schema_privilege('mojekpir_app', 'public', 'CREATE')", connection);
        ((bool)(await createCmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!).ShouldBeFalse();
    }
}
