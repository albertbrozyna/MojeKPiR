using System.Globalization;
using Npgsql;

namespace MojeKpir.Testing.Postgres;

/// <summary>
/// Wiersze zbudowane z samego katalogu bazy (typy kolumn, NOT NULL), bez udziału aplikacji — dzięki temu test obejmuje każdą tabelę, także przyszłą.
/// Wolno używać tylko na bazie testowej własnej klasy: <see cref="PrzygotujAsync"/> zdejmuje klucze obce oraz ograniczenia CHECK i EXCLUDE.
/// </summary>
public static class SyntetyczneWiersze
{
    public static Task PrzygotujAsync(NpgsqlConnection wlasciciel, CancellationToken cancellationToken) =>
        WykonajAsync(wlasciciel, """
            DO $$ DECLARE r record; BEGIN
              FOR r IN SELECT conrelid::regclass AS t, conname FROM pg_constraint
                       WHERE connamespace = 'public'::regnamespace AND contype IN ('f', 'c', 'x') AND conparentid = 0 AND conrelid <> 0
                       ORDER BY contype = 'f' DESC LOOP
                EXECUTE format('ALTER TABLE %s DROP CONSTRAINT %I', r.t, r.conname);
              END LOOP;
            END $$;
            """, cancellationToken);

    /// <summary>INSERT z kolumnami wymaganymi (bez wartości domyślnej) oraz podanymi w <paramref name="wartosci"/> (literały SQL).</summary>
    public static async Task<string> InsertAsync(NpgsqlConnection polaczenie, string tabela, IReadOnlyDictionary<string, string> wartosci, int ziarno, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wartosci);
        var kolumny = new List<string>();
        var literaly = new List<string>();
        await using var command = new NpgsqlCommand("""
            SELECT a.attname, format_type(a.atttypid, NULL), t.typcategory::text
            FROM pg_attribute a JOIN pg_type t ON t.oid = a.atttypid
            WHERE a.attrelid = ('public.' || quote_ident(@t))::regclass AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = '' AND a.attidentity = ''
              AND ((a.attnotnull AND NOT a.atthasdef) OR a.attname = ANY(@k))
            ORDER BY a.attnum
            """, polaczenie);
        command.Parameters.AddWithValue("t", tabela);
        command.Parameters.AddWithValue("k", wartosci.Keys.ToArray());
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var nazwa = reader.GetString(0);
                kolumny.Add($"\"{nazwa}\"");
                literaly.Add(wartosci.TryGetValue(nazwa, out var podana) ? podana : Literal(reader.GetString(1), reader.GetString(2), ziarno));
            }
        }

        return $"INSERT INTO \"{tabela}\" ({string.Join(", ", kolumny)}) VALUES ({string.Join(", ", literaly)})";
    }

    public static async Task<int> WykonajAsync(NpgsqlConnection polaczenie, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, polaczenie);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string Literal(string typ, string kategoria, int ziarno) => (typ, kategoria) switch
    {
        ("uuid", _) => $"'{Guid.CreateVersion7()}'",
        ("jsonb" or "json", _) => "'{}'",
        ("bytea", _) => @"'\x00'",
        (_, "A") => "'{}'",
        (_, "N") => ziarno.ToString(CultureInfo.InvariantCulture),
        (_, "B") => "false",
        (_, "S") => $"'{(char)('a' + ziarno)}'",
        ("date", _) => "'2026-01-01'",
        (_, "D") => typ.StartsWith("time ", StringComparison.Ordinal) ? "'00:00'" : "'2026-01-01T00:00:00Z'",
        (_, "T") => "'0'",
        (_, "R") => "'empty'",
        _ => throw new NotSupportedException($"Typ {typ} ({kategoria}) — dopisz wartość przykładową w {nameof(SyntetyczneWiersze)}."),
    };
}
