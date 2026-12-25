using System.Globalization;
using System.Text.Json;
using MojeKpir.Application.Wymiana;
using MojeKpir.Application.Wymiana.Formaty;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Infrastructure.Wymiana;

/// <summary>
/// JSON o własnym, wersjonowanym schemacie (docs/WYMIANA-DANYCH.md): <c>{"schemat":"mojekpir.wymiana","wersja":1,"encja":"kontrahenci","rekordy":[{…}]}</c>.
/// Rekord to płaski albo zagnieżdżony obiekt (klucz <c>adres.ulica</c> ⇔ <c>"adres":{"ulica":…}</c>, pola własne w <c>"pw"</c>); dopuszczalna jest też goła tablica
/// rekordów. Wartości są niezależne od ustawień regionalnych (ISO daty, kropka dziesiętna). Parser ogranicza głębokość, liczbę rekordów i kolumn.
/// </summary>
public sealed class JsonExchangeFormat : IDataExchangeFormat
{
    public const string SchemaName = "mojekpir.wymiana";
    public const int SchemaVersion = 1;
    private const int MaxDepth = 6;

    public string Code => "json";

    public string Name => "JSON (schemat mojekpir.wymiana v1)";

    public string ContentType => "application/json; charset=utf-8";

    public string FileExtension => "json";

    public bool CanRead => true;

    public bool CanWrite => true;

    public bool InvariantValues => true;

    public bool Recognizes(string? fileName, ReadOnlySpan<byte> content)
    {
        if (fileName?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ?? false)
        {
            return true;
        }

        var i = 0;
        if (content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF)
        {
            i = 3;
        }

        while (i < content.Length && content[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            i++;
        }

        return i < content.Length && content[i] is (byte)'{' or (byte)'[';
    }

    public Result<TabularData> Read(byte[] content, OpcjeFormatu options, WymianaLimits limits)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);
        var text = TextDecoding.Decode(content, "utf-8");
        if (text.IsFailure)
        {
            return text.Error;
        }

        try
        {
            using var doc = JsonDocument.Parse(text.Value, new JsonDocumentOptions { MaxDepth = MaxDepth + 4, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            var root = doc.RootElement;
            string? entity = null;
            JsonElement records;
            if (root.ValueKind == JsonValueKind.Array)
            {
                records = root;
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                if (!root.TryGetProperty("schemat", out var schema) || schema.ValueKind != JsonValueKind.String || schema.GetString() != SchemaName)
                {
                    return Error.Validation("wymiana.json.schemat", $"Oczekiwano pola \"schemat\": \"{SchemaName}\".");
                }

                if (!root.TryGetProperty("wersja", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v != SchemaVersion)
                {
                    return Error.Validation("wymiana.json.wersja", $"Nieobsługiwana wersja schematu (obsługiwana: {SchemaVersion}).");
                }

                if (root.TryGetProperty("encja", out var e) && e.ValueKind == JsonValueKind.String)
                {
                    entity = e.GetString();
                }

                if (!root.TryGetProperty("rekordy", out records) || records.ValueKind != JsonValueKind.Array)
                {
                    return Error.Validation("wymiana.json.rekordy", "Brak tablicy \"rekordy\".");
                }
            }
            else
            {
                return Error.Validation("wymiana.json.struktura", "Oczekiwano obiektu ze schematem albo tablicy rekordów.");
            }

            var headers = new List<string>();
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            var flat = new List<Dictionary<string, string?>>();
            foreach (var record in records.EnumerateArray())
            {
                if (flat.Count >= limits.MaxRows + 1)
                {
                    break;
                }

                if (record.ValueKind != JsonValueKind.Object)
                {
                    return Error.Validation("wymiana.json.rekord", $"Rekord {flat.Count + 1} nie jest obiektem.");
                }

                var values = new Dictionary<string, string?>(StringComparer.Ordinal);
                var error = Flatten(record, string.Empty, 0, values, limits, options);
                if (error is not null)
                {
                    return error;
                }

                foreach (var key in values.Keys.Where(k => !index.ContainsKey(k)))
                {
                    if (headers.Count >= limits.MaxColumns)
                    {
                        return Error.Validation("wymiana.za_wiele_kolumn", $"Plik ma więcej niż {limits.MaxColumns} kolumn.");
                    }

                    index[key] = headers.Count;
                    headers.Add(key);
                }

                flat.Add(values);
            }

            if (flat.Count == 0)
            {
                return Error.Validation("wymiana.pusty_plik", "Plik nie zawiera rekordów.");
            }

            var truncated = flat.Count > limits.MaxRows;
            var rows = flat.Take(limits.MaxRows).Select(r => (IReadOnlyList<string?>)[.. headers.Select(h => r.GetValueOrDefault(h))]).ToList();
            return new TabularData(headers, rows, headers.Count) { Truncated = truncated, EntityCode = entity };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: tekst z niesparowanym surogatem (np. "\ud800") — JSON składniowo poprawny, ale nieczytelny.
            return Error.Validation("wymiana.json.niepoprawny", "Plik nie jest poprawnym JSON.");
        }
    }

    private static Error? Flatten(JsonElement element, string prefix, int depth, Dictionary<string, string?> output, WymianaLimits limits, OpcjeFormatu options)
    {
        if (depth > 3)
        {
            return Error.Validation("wymiana.json.glebokosc", "Zbyt głębokie zagnieżdżenie rekordu (maks. 3 poziomy).");
        }

        foreach (var property in element.EnumerateObject())
        {
            var key = prefix.Length == 0 ? property.Name : prefix + "." + property.Name;
            if (key.Length > ReguliWymiany.MaksKluczPola)
            {
                return Error.Validation("wymiana.json.klucz", $"Klucz „{key[..40]}…” jest za długi.");
            }

            var value = property.Value;
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    var error = Flatten(value, key, depth + 1, output, limits, options);
                    if (error is not null)
                    {
                        return error;
                    }

                    break;
                case JsonValueKind.Array:
                    return Error.Validation("wymiana.json.tablica", $"Pole „{key}” jest tablicą — tablice nie są obsługiwane w rekordach.");
                case JsonValueKind.String:
                    var s = value.GetString();
                    if (s is { } && s.Length > limits.MaxCellLength)
                    {
                        return Error.Validation("wymiana.komorka_za_dluga", $"Komórka przekracza {limits.MaxCellLength} znaków.");
                    }

                    output[key] = string.IsNullOrEmpty(s) ? null : s;
                    break;
                case JsonValueKind.Number:
                    output[key] = value.GetRawText();
                    break;
                case JsonValueKind.True:
                    output[key] = "true";
                    break;
                case JsonValueKind.False:
                    output[key] = "false";
                    break;
                default:
                    output[key] = null;
                    break;
            }
        }

        return null;
    }

    public Result Write(ExchangeExportData data, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(destination);
        using var writer = new Utf8JsonWriter(destination, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        writer.WriteStartObject();
        writer.WriteString("schemat", SchemaName);
        writer.WriteNumber("wersja", SchemaVersion);
        writer.WriteString("encja", data.EntityCode);
        writer.WriteString("wygenerowano", data.GeneratedAt.ToString("o", CultureInfo.InvariantCulture));
        writer.WriteBoolean("obcieto", data.Truncated);
        writer.WriteStartArray("rekordy");
        foreach (var row in data.Rows)
        {
            WriteRecord(writer, data.Columns, row);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        return Result.Success();
    }

    private static void WriteRecord(Utf8JsonWriter writer, IReadOnlyList<ExchangeField> columns, IReadOnlyList<object?> row)
    {
        // Klucze kropkowane (adres.ulica) wracają do postaci zagnieżdżonej; kolumny tego samego prefiksu sąsiadują ze sobą (kolejność pól encji).
        var tree = new SortedTree();
        for (var i = 0; i < columns.Count; i++)
        {
            tree.Add(columns[i].Key.Split('.'), columns[i].Type, i < row.Count ? row[i] : null);
        }

        tree.WriteObject(writer);
    }

    private sealed class SortedTree
    {
        private readonly List<(string Name, SortedTree? Child, ExchangeFieldType Type, object? Value)> _items = [];

        public void Add(string[] path, ExchangeFieldType type, object? value)
        {
            if (path.Length == 1)
            {
                _items.Add((path[0], null, type, value));
                return;
            }

            var existing = _items.FindIndex(x => x.Child is not null && x.Name == path[0]);
            SortedTree child;
            if (existing >= 0)
            {
                child = _items[existing].Child!;
            }
            else
            {
                child = new SortedTree();
                _items.Add((path[0], child, type, null));
            }

            child.Add(path[1..], type, value);
        }

        public void WriteObject(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            foreach (var (name, child, type, value) in _items)
            {
                writer.WritePropertyName(name);
                if (child is not null)
                {
                    child.WriteObject(writer);
                    continue;
                }

                switch (value)
                {
                    case null:
                        writer.WriteNullValue();
                        break;
                    case bool b:
                        writer.WriteBooleanValue(b);
                        break;
                    case int i:
                        writer.WriteNumberValue(i);
                        break;
                    case long l:
                        writer.WriteNumberValue(l);
                        break;
                    case decimal d:
                        writer.WriteNumberValue(d);
                        break;
                    case DateOnly date:
                        writer.WriteStringValue(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                        break;
                    default:
                        writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                        break;
                }

                _ = type;
            }

            writer.WriteEndObject();
        }
    }
}
