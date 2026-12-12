using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Każda tabela z <c>tenant_id</c> musi być jawnie zadeklarowana w rejestrze backupu (nowy moduł = nowy <c>IBackupContributor</c>).</summary>
public sealed class BackupCompletenessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Kazda_tabela_z_tenant_id_jest_zadeklarowana_w_rejestrze_backupu()
    {
        var tabele = new List<string>();
        await using (var conn = new NpgsqlConnection(factory.OwnerConnectionString))
        {
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            await using var cmd = new NpgsqlCommand(
                """
                SELECT c.table_name FROM information_schema.columns c
                JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
                WHERE c.table_schema = 'public' AND c.column_name = 'tenant_id' AND c.table_name <> 'tenants'
                """, conn);
            await using var reader = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                tabele.Add(reader.GetString(0));
            }
        }

        using var scope = factory.Services.CreateScope();
        var zadeklarowane = scope.ServiceProvider.GetRequiredService<BackupModules>().TableNames.ToHashSet(StringComparer.Ordinal);
        tabele.Where(t => !zadeklarowane.Contains(t)).ShouldBeEmpty("tabele z tenant_id bez deklaracji w IBackupContributor (Restore/ExportOnly/Excluded z uzasadnieniem)");
        zadeklarowane.Where(t => !tabele.Contains(t)).ShouldBeEmpty("deklaracja wskazuje nieistniejącą tabelę");
    }
}
