using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Api.Hosting;

/// <summary>
/// Polecenie <c>seed-rules</c>: idempotentny upsert plików danych reguł rolą właściciela
/// (<c>MOJEKPIR_MIGRATIONS_CONNECTION</c>) — uruchamiane po migracjach; aplikacja działa rolą bez prawa zapisu do reguł.
/// </summary>
internal static class RuleSeedCommand
{
    public static async Task<int> RunAsync()
    {
        var connection = Environment.GetEnvironmentVariable("MOJEKPIR_MIGRATIONS_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection))
        {
            await Console.Error.WriteLineAsync("Brak MOJEKPIR_MIGRATIONS_CONNECTION (connection string roli właściciela).");
            return 2;
        }

        var changed = await RuleDataSeeder.SeedAsync(
            connection, [typeof(RuleDataSeeder).Assembly, typeof(RuleSeedCommand).Assembly], CancellationToken.None);
        await Console.Out.WriteLineAsync($"Zmienione rekordy reguł: {changed}.");
        return 0;
    }
}
