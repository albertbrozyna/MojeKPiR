using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.Jobs;
using MojeKpir.Domain.SharedKernel.Primitives;
using Npgsql;

namespace MojeKpir.Testing;

/// <summary>
/// Kontrola po każdej klasie testów API (przy zwalnianiu fabryki), na danych zapisanych naprawdę przez aplikację:
/// 1) szyfrogram wolno trzymać tylko w kolumnie zgłoszonej przez <see cref="IReencryptable.Kolumny"/>,
/// 2) po rotacji DEK każda taka wartość daje się odszyfrować i zapisać nowym kluczem — także w wierszach już zablokowanych triggerami (wystawiona faktura, paczka z plikiem).
/// </summary>
public static class KontrolaSzyfrogramow
{
    private const string Wzorzec = "v1\\.([0-9]+)\\.[A-Za-z0-9_-]{16}\\.[A-Za-z0-9_-]{22}";

    /// <summary>Kolumny z szyfrogramem bez ponownego szyfrowania — z uzasadnieniem.</summary>
    public static readonly IReadOnlyDictionary<string, string> Wyjatki = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["backupy.haslo_zaszyfrowane"] = "hasło czeka tylko do wykonania zlecenia, potem jest zerowane; do tego czasu odczytuje je stary klucz",
        ["restore_operacje.haslo_zaszyfrowane"] = "j.w.",
    };

    private sealed record Znalezisko(string Kolumna, Guid? Tenant, int Wersja);

    public static async Task SprawdzAsync(IServiceProvider services, string administrator, CancellationToken cancellationToken)
    {
        await using var db = new NpgsqlConnection(administrator);
        await db.OpenAsync(cancellationToken);
        var znalezione = (await SzukajAsync(db, cancellationToken)).Where(z => !Wyjatki.ContainsKey(z.Kolumna)).ToList();
        if (znalezione.Count == 0)
        {
            return;
        }

        var zgloszone = services.GetServices<IReencryptable>().SelectMany(r => r.Kolumny).ToHashSet(StringComparer.Ordinal);
        var bezOpieki = znalezione.Select(z => z.Kolumna).Distinct().Where(k => !zgloszone.Contains(k)).ToList();
        if (bezOpieki.Count > 0)
        {
            throw new InvalidOperationException($"Szyfrogram w kolumnie bez IReencryptable (po rotacji zostałby na starym kluczu): {string.Join(", ", bezOpieki)}");
        }

        // Po jednej firmie na kolumnę wystarczy: chodzi o każdy rodzaj danych, nie o każdy wiersz testów.
        var firmy = znalezione.GroupBy(z => z.Kolumna).Select(g => g.OrderBy(z => z.Tenant).Last().Tenant).Distinct().ToList();
        foreach (var firma in firmy)
        {
            TenantId? tenant = firma is { } id ? new TenantId(id) : null;
            using var scope = services.CreateScope();
            var wersja = await scope.ServiceProvider.GetRequiredService<IDekRotation>().RotateAsync(tenant, cancellationToken);
            await scope.ServiceProvider.GetRequiredService<ReencryptionRunner>().RunAsync(tenant, 50, cancellationToken);
            var stare = (await SzukajAsync(db, cancellationToken)).Where(z => z.Tenant == firma && z.Wersja != wersja && !Wyjatki.ContainsKey(z.Kolumna)).Select(z => z.Kolumna).ToList();
            if (stare.Count > 0)
            {
                throw new InvalidOperationException($"Po rotacji klucza na starym kluczu zostały: {string.Join(", ", stare)}");
            }
        }
    }

    private static async Task<List<Znalezisko>> SzukajAsync(NpgsqlConnection db, CancellationToken cancellationToken)
    {
        var tabele = await ListaAsync(db, """
            SELECT string_agg(format('SELECT %L WHERE EXISTS (SELECT 1 FROM public.%I x WHERE x::text ~ $w$%s$w$)', relname, relname, @w), ' UNION ALL ')
            FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relkind = 'r' AND relname NOT LIKE 'qrtz%'
            """, r => r.GetString(0), cancellationToken);
        var zSzyfrogramem = await ListaAsync(db, tabele[0], r => r.GetString(0), cancellationToken);
        var wynik = new List<Znalezisko>();
        foreach (var tabela in zSzyfrogramem)
        {
            var kolumny = await ListaAsync(
                db, $"SELECT attname::text FROM pg_attribute WHERE attrelid = 'public.\"{tabela}\"'::regclass AND attnum > 0 AND NOT attisdropped AND atttypid NOT IN ('uuid'::regtype, 'bytea'::regtype)",
                r => r.GetString(0), cancellationToken);
            var tenant = (await ListaAsync(
                db, $"SELECT attname::text FROM pg_attribute WHERE attrelid = 'public.\"{tabela}\"'::regclass AND attname = 'tenant_id'", r => r.GetString(0), cancellationToken)).Count == 1 ? "tenant_id" : "NULL::uuid";
            foreach (var kolumna in kolumny)
            {
                wynik.AddRange(await ListaAsync(
                    db,
                    $"SELECT DISTINCT {tenant}, m[1]::int FROM public.\"{tabela}\", regexp_matches(\"{kolumna}\"::text, @w, 'g') m",
                    r => new Znalezisko($"{tabela}.{kolumna}", r.IsDBNull(0) ? null : r.GetGuid(0), r.GetInt32(1)),
                    cancellationToken));
            }
        }

        return wynik;
    }

    private static async Task<List<T>> ListaAsync<T>(NpgsqlConnection db, string sql, Func<NpgsqlDataReader, T> mapuj, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, db);
        if (sql.Contains("@w", StringComparison.Ordinal))
        {
            command.Parameters.AddWithValue("w", Wzorzec);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var wynik = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            wynik.Add(mapuj(reader));
        }

        return wynik;
    }
}
