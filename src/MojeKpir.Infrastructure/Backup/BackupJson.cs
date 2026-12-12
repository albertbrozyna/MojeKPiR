using System.Text;
using System.Text.Json;
using MojeKpir.Application.Backup;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>Serializacja JSON archiwum (System.Text.Json) — Application używa wyłącznie własnego drzewa <see cref="DataNode"/>.</summary>
internal sealed class BackupJson : IBackupJson
{
    private static readonly JsonSerializerOptions ManifestOptions = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public string Serialize(DataNode node) => DataJson.Serialize(node);

    public DataNode? Parse(string json) => DataJson.Parse(json);

    public byte[] SerializeManifest(BackupManifest manifest) => JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestOptions);

    public BackupManifest DeserializeManifest(byte[] json)
    {
        try
        {
            return JsonSerializer.Deserialize<BackupManifest>(json, ManifestOptions) ?? throw new BackupFormatException("Pusty manifest.");
        }
        catch (JsonException ex)
        {
            throw new BackupFormatException("Niepoprawny manifest.", ex);
        }
    }
}

internal static class DataJson
{
    public static DataNode? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return From(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new BackupFormatException("Niepoprawny JSON.", ex);
        }
    }

    public static string Serialize(DataNode? node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            Write(writer, node);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static DataNode? From(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.True => DataValue.Create(true),
        JsonValueKind.False => DataValue.Create(false),
        JsonValueKind.Number => DataValue.Number(element.GetRawText()),
        JsonValueKind.String => DataValue.Create(element.GetString()!),
        JsonValueKind.Array => FromArray(element),
        _ => FromObject(element),
    };

    private static DataArray FromArray(JsonElement element)
    {
        var array = new DataArray();
        foreach (var item in element.EnumerateArray())
        {
            array.Add(From(item));
        }

        return array;
    }

    private static DataObject FromObject(JsonElement element)
    {
        var obj = new DataObject();
        foreach (var property in element.EnumerateObject())
        {
            obj[property.Name] = From(property.Value);
        }

        return obj;
    }

    private static void Write(Utf8JsonWriter writer, DataNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;
            case DataValue { Kind: DataKind.Bool } b:
                writer.WriteBooleanValue(b.Text == "true");
                break;
            case DataValue { Kind: DataKind.Number } n:
                writer.WriteRawValue(n.Text);
                break;
            case DataValue v:
                writer.WriteStringValue(v.Text);
                break;
            case DataArray a:
                writer.WriteStartArray();
                foreach (var item in a)
                {
                    Write(writer, item);
                }

                writer.WriteEndArray();
                break;
            case DataObject o:
                writer.WriteStartObject();
                foreach (var (key, value) in o)
                {
                    writer.WritePropertyName(key);
                    Write(writer, value);
                }

                writer.WriteEndObject();
                break;
        }
    }
}
