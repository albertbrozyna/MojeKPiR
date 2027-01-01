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

    private const string OsobistePominiete = "Restore bierze tylko wiersze bez użytkownika (ImportFilter).";

    /// <summary>Kolumny uuid, które nie wskazują wiersza archiwum, z powodem.</summary>
    private static readonly Dictionary<string, string> BezOdwolania = new(StringComparer.Ordinal)
    {
        ["platnosci.kompensata_id"] = "Wspólny numer pary płatności, a nie ID wiersza — zgodność w parze zostaje.",
        ["kalendarz_terminy.adresat_user_id"] = "Restore zeruje adresata (ZerujAdresataTransformer).",
        ["audyt_archiwalny.zrodlo_tenant_id"] = "ID firmy źródłowej — ślad pochodzenia, celowo stare.",
        ["akcje_dostosowania.uzytkownik_id"] = OsobistePominiete,
        ["uklady_ui.uzytkownik_id"] = OsobistePominiete,
        ["uklady_ui_wersje.uzytkownik_id"] = OsobistePominiete,
        ["raporty_wlasne.uzytkownik_id"] = OsobistePominiete,
        ["raporty_wlasne_wersje.uzytkownik_id"] = OsobistePominiete,
    };

    /// <summary>Restore nadaje wierszom nowe ID. Niezadeklarowane odwołanie zostałoby stare, a wtedy np. auto-księgowanie uznałoby dokument za nieujęty i dodało drugi zapis.</summary>
    [Fact]
    public async Task Kazde_odwolanie_uuid_jest_zadeklarowane_do_przemapowania()
    {
        var kolumny = new List<(string Tabela, string Kolumna)>();
        await using (var conn = new NpgsqlConnection(factory.OwnerConnectionString))
        {
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            await using var cmd = new NpgsqlCommand(
                "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = 'public' AND (udt_name = 'uuid' OR udt_name = '_uuid') AND column_name <> 'tenant_id'", conn);
            await using var reader = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                kolumny.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        using var scope = factory.Services.CreateScope();
        var tabele = scope.ServiceProvider.GetRequiredService<BackupModules>().Contributors.SelectMany(c => c.Tables).Where(t => t.Mode == BackupTableMode.Restore).ToDictionary(t => t.Name);
        kolumny.Where(k => tabele.TryGetValue(k.Tabela, out var t) && k.Kolumna != t.PrimaryKey && !t.ForeignKeys.Concat(t.OptionalForeignKeys).Concat(t.UserColumns).Contains(k.Kolumna))
            .Select(k => $"{k.Tabela}.{k.Kolumna}").Where(k => !BezOdwolania.ContainsKey(k))
            .ShouldBeEmpty("kolumny uuid bez deklaracji w ForeignKeys/OptionalForeignKeys/UserColumns");
    }
}
