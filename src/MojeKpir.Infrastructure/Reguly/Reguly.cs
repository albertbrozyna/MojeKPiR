using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Caching.Memory;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Security;
using Npgsql;

namespace MojeKpir.Infrastructure.Reguly;

internal sealed class RegulaWartoscRecord
{
    public string Klucz { get; set; } = string.Empty;

    public DateOnly ObowiazujeOd { get; set; }

    public DateOnly? ObowiazujeDo { get; set; }

    public string Wartosc { get; set; } = string.Empty;

    public string ZrodloUrl { get; set; } = string.Empty;

    public string ZrodloAkt { get; set; } = string.Empty;

    public string ZrodloJednostka { get; set; } = string.Empty;

    public DateOnly? ZweryfikowanoDnia { get; set; }

    public string Status { get; set; } = string.Empty;

    public WartoscReguly ToDomain() => new(
        Klucz, AuditCanonical.Canonicalize(JsonNode.Parse(Wartosc)), ObowiazujeOd, ObowiazujeDo,
        new ZrodloReguly(ZrodloUrl, ZrodloAkt, ZrodloJednostka), ZweryfikowanoDnia, Enum.Parse<StatusReguly>(Status));
}

internal sealed class RegulaWartoscConfiguration : IEntityTypeConfiguration<RegulaWartoscRecord>
{
    public void Configure(EntityTypeBuilder<RegulaWartoscRecord> builder)
    {
        builder.ToTable("reguly_wartosci");
        builder.HasKey(x => new { x.Klucz, x.ObowiazujeOd });
        builder.Property(x => x.Klucz).HasMaxLength(100);
        builder.Property(x => x.Wartosc).HasColumnType("jsonb");
        builder.Property(x => x.ZrodloUrl).HasMaxLength(1000);
        builder.Property(x => x.ZrodloAkt).HasMaxLength(500);
        builder.Property(x => x.ZrodloJednostka).HasMaxLength(500);
        builder.Property(x => x.Status).HasMaxLength(20);
    }
}

/// <summary>Reguły z bazy. Tabela jest globalna i mała, a jedno żądanie pyta o nią nawet kilkadziesiąt razy, dlatego całość jest buforowana w pamięci procesu (ADR-106).</summary>
public sealed class RuleStore(AppDbContext db, IMemoryCache cache, Microsoft.Extensions.Options.IOptions<RuleOptions> options) : IRuleStore
{
    private const string Klucz = "reguly:wszystkie";

    public async Task<IReadOnlyList<WartoscReguly>> ListAsync(string? prefix, CancellationToken cancellationToken)
    {
        if (!cache.TryGetValue(Klucz, out IReadOnlyList<WartoscReguly>? wszystkie) || wszystkie is null)
        {
            wszystkie = [.. (await db.Set<RegulaWartoscRecord>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false)).Select(r => r.ToDomain())];
            if (options.Value.BuforSekundy > 0)
            {
                cache.Set(Klucz, wszystkie, TimeSpan.FromSeconds(options.Value.BuforSekundy));
            }
        }

        return string.IsNullOrEmpty(prefix) ? wszystkie : [.. wszystkie.Where(r => r.Klucz.StartsWith(prefix, StringComparison.Ordinal))];
    }
}

internal sealed class RuleValueSerializer : IRuleValueSerializer
{
    // Enumy w danych zapisujemy nazwą (czytelność plików); konwerter przyjmuje też wartości liczbowe — dotychczasowe dane bez zmian.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public Result<T> Deserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) is { } value
                ? value
                : Error.Failure("regula.wartosc", "Pusta wartość reguły.");
        }
        catch (JsonException)
        {
            return Error.Failure("regula.wartosc", "Wartość reguły ma niepoprawny format.");
        }
    }
}

/// <summary>Cache zapytań w pamięci procesu.</summary>
internal sealed class MemoryQueryCache(IMemoryCache cache) : IQueryCache
{
    public bool TryGet<T>(string key, out T? value) => cache.TryGetValue(key, out value);

    public void Set<T>(string key, T value, TimeSpan duration) => cache.Set(key, value, duration);
}

/// <summary>Plik danych reguł → rekordy domenowe z walidacją schematu (ręczną) i kanonizacją wartości.</summary>
public static class RuleFileParser
{
    public static IReadOnlyList<WartoscReguly> Parse(string json, string fileName)
    {
        var root = JsonNode.Parse(json) as JsonArray ?? throw new InvalidDataException($"{fileName}: oczekiwano tablicy rekordów.");
        if (root.Count == 0)
        {
            throw new InvalidDataException($"{fileName}: pusta tablica.");
        }

        var allowed = new HashSet<string>(["klucz", "wartosc", "obowiazujeOd", "obowiazujeDo", "zrodlo", "zweryfikowanoDnia", "status"], StringComparer.Ordinal);
        var list = new List<WartoscReguly>();
        foreach (var node in root)
        {
            var o = node as JsonObject ?? throw new InvalidDataException($"{fileName}: rekord nie jest obiektem.");
            var unknown = o.Select(p => p.Key).Where(k => !allowed.Contains(k)).ToList();
            if (unknown.Count > 0)
            {
                throw new InvalidDataException($"{fileName}: nieznane pola: {string.Join(", ", unknown)}.");
            }

            foreach (var required in new[] { "klucz", "wartosc", "obowiazujeOd", "zrodlo", "status" })
            {
                if (!o.ContainsKey(required))
                {
                    throw new InvalidDataException($"{fileName}: brak pola '{required}'.");
                }
            }

            var zrodlo = o["zrodlo"] as JsonObject ?? throw new InvalidDataException($"{fileName}: 'zrodlo' musi być obiektem.");
            var record = new WartoscReguly(
                o["klucz"]!.GetValue<string>(),
                AuditCanonical.Canonicalize(o["wartosc"]),
                DateOnly.Parse(o["obowiazujeOd"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture),
                o["obowiazujeDo"] is { } to ? DateOnly.Parse(to.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) : null,
                new ZrodloReguly(
                    zrodlo["url"]?.GetValue<string>() ?? string.Empty, zrodlo["akt"]?.GetValue<string>() ?? string.Empty, zrodlo["jednostka"]?.GetValue<string>() ?? string.Empty),
                o["zweryfikowanoDnia"] is { } verified ? DateOnly.Parse(verified.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) : null,
                Enum.Parse<StatusReguly>(o["status"]!.GetValue<string>()));
            var valid = record.Waliduj();
            if (valid.IsFailure)
            {
                throw new InvalidDataException($"{fileName}: {valid.Error.Message}");
            }

            list.Add(record);
        }

        var overlap = HistoriaReguly.WalidujBrakNakladania(list);
        return overlap.IsFailure ? throw new InvalidDataException($"{fileName}: {overlap.Error.Message}") : list;
    }
}

/// <summary>
/// Idempotentny upsert plików danych reguł (osadzone zasoby <c>Reguly/Dane/**/*.json</c>) rolą właściciela — w migratorze/poleceniu <c>seed-rules</c>.
/// Rekord zweryfikowany różny od pliku to błąd (wymusza nowy rekord z nowym przedziałem, nie edycję); wyjątkiem jest zamknięcie przedziału bezterminowego.
/// </summary>
public sealed class RuleDataSeeder
{
    public static IReadOnlyList<(string Name, string Json)> EmbeddedFiles(IEnumerable<Assembly> assemblies) =>
        [.. assemblies.Distinct().SelectMany(a => a.GetManifestResourceNames()
            .Where(n => n.Contains(".Reguly.Dane.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal) && !n.EndsWith(".schema.json", StringComparison.Ordinal))
            .Select(n =>
            {
                using var reader = new StreamReader(a.GetManifestResourceStream(n)!);
                return (n, reader.ReadToEnd());
            }))];

    public static Task<int> SeedAsync(string ownerConnectionString, IEnumerable<Assembly> assemblies, CancellationToken cancellationToken) =>
        SeedFilesAsync(ownerConnectionString, EmbeddedFiles(assemblies), cancellationToken);

    public static async Task<int> SeedFilesAsync(string ownerConnectionString, IEnumerable<(string Name, string Json)> files, CancellationToken cancellationToken)
    {
        var records = files.SelectMany(f => RuleFileParser.Parse(f.Json, f.Name)).ToList();
        var overlap = HistoriaReguly.WalidujBrakNakladania(records);
        if (overlap.IsFailure)
        {
            throw new InvalidDataException(overlap.Error.Message);
        }

        await using var connection = new NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var changed = 0;
        foreach (var record in records.OrderBy(r => r.Klucz, StringComparer.Ordinal).ThenBy(r => r.ObowiazujeOd))
        {
            // Kolejność ma znaczenie: stary przedział musi się zamknąć, zanim wejdzie następny.
            var existing = await ReadAsync(connection, tx, record.Klucz, record.ObowiazujeOd, cancellationToken).ConfigureAwait(false);
            if (existing is null)
            {
                await WriteAsync(connection, tx, record, insert: true, cancellationToken).ConfigureAwait(false);
                changed++;
            }
            else if (!existing.TaSamaTresc(record))
            {
                if (existing.Status == StatusReguly.Zweryfikowana && !existing.ZamykaJa(record))
                {
                    throw new InvalidOperationException(
                        $"Reguła zweryfikowana '{record.Klucz}' od {record.ObowiazujeOd:yyyy-MM-dd} różni się od pliku — dodaj nowy rekord (nowy przedział) zamiast edycji.");
                }

                await WriteAsync(connection, tx, record, insert: false, cancellationToken).ConfigureAwait(false);
                changed++;
            }
        }

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return changed;
    }

    private static async Task<WartoscReguly?> ReadAsync(NpgsqlConnection c, NpgsqlTransaction tx, string key, DateOnly from, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "SELECT klucz, wartosc::text, obowiazuje_od, obowiazuje_do, zrodlo_url, zrodlo_akt, zrodlo_jednostka, zweryfikowano_dnia, status FROM reguly_wartosci WHERE klucz = @k AND obowiazuje_od = @f", c, tx);
        command.Parameters.AddWithValue("k", key);
        command.Parameters.AddWithValue("f", from);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        return new WartoscReguly(
            reader.GetString(0), AuditCanonical.Canonicalize(JsonNode.Parse(reader.GetString(1))), reader.GetFieldValue<DateOnly>(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3), new ZrodloReguly(reader.GetString(4), reader.GetString(5), reader.GetString(6)),
            reader.IsDBNull(7) ? null : reader.GetFieldValue<DateOnly>(7), Enum.Parse<StatusReguly>(reader.GetString(8)));
    }

    private static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, WartoscReguly r, bool insert, CancellationToken ct)
    {
        var sql = insert
            ? "INSERT INTO reguly_wartosci (klucz, obowiazuje_od, obowiazuje_do, wartosc, zrodlo_url, zrodlo_akt, zrodlo_jednostka, zweryfikowano_dnia, status) VALUES (@k, @f, @t, CAST(@w AS jsonb), @u, @a, @j, @v, @s)"
            : "UPDATE reguly_wartosci SET obowiazuje_do = @t, wartosc = CAST(@w AS jsonb), zrodlo_url = @u, zrodlo_akt = @a, zrodlo_jednostka = @j, zweryfikowano_dnia = @v, status = @s WHERE klucz = @k AND obowiazuje_od = @f";
        await using var command = new NpgsqlCommand(sql, c, tx);
        command.Parameters.AddWithValue("k", r.Klucz);
        command.Parameters.AddWithValue("f", r.ObowiazujeOd);
        command.Parameters.AddWithValue("t", (object?)r.ObowiazujeDo ?? DBNull.Value);
        command.Parameters.AddWithValue("w", r.WartoscJson);
        command.Parameters.AddWithValue("u", r.Zrodlo.Url);
        command.Parameters.AddWithValue("a", r.Zrodlo.Akt);
        command.Parameters.AddWithValue("j", r.Zrodlo.Jednostka);
        command.Parameters.AddWithValue("v", (object?)r.ZweryfikowanoDnia ?? DBNull.Value);
        command.Parameters.AddWithValue("s", r.Status.ToString());
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
