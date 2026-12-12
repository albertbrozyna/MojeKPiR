using System.Text.Json.Nodes;

namespace MojeKpir.Mcp.Catalog;

/// <summary>Parametr operacji (<c>in</c>: path, query, header).</summary>
public sealed record OpenApiParameter(string Name, string In, bool Required, JsonObject Schema);

/// <summary>Operacja REST z migawki OpenAPI. <see cref="Path"/> jest względem <c>/api/v1</c> (dla tras BFF — pełna ścieżka).</summary>
public sealed record OpenApiOperation(
    string Method,
    string Path,
    bool IsVersionedApi,
    IReadOnlyList<OpenApiParameter> Parameters,
    string? BodyContentType,
    bool BodyRequired,
    JsonObject? BodySchema)
{
    /// <summary>Klucz operacji, np. <c>GET /kontrahenci/{id}</c>.</summary>
    public string Key => $"{Method} {Path}";

    public bool IsMultipart => BodyContentType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>Migawka kontraktu API (<c>docs/api/openapi-v1.json</c> osadzona w assembly albo pobrana z działającego API).</summary>
public sealed class OpenApiSnapshot
{
    private const string VersionedPrefix = "/api/v{version}";
    private const int MaxSchemaDepth = 8;
    private static readonly string[] Methods = ["get", "post", "put", "patch", "delete"];
    private readonly JsonObject _schemas;

    private OpenApiSnapshot(JsonObject document)
    {
        _schemas = document["components"]?["schemas"] as JsonObject ?? [];
        var operations = new List<OpenApiOperation>();
        foreach (var (rawPath, pathItem) in (document["paths"] as JsonObject) ?? [])
        {
            if (pathItem is not JsonObject item)
            {
                continue;
            }

            var versioned = rawPath.StartsWith(VersionedPrefix, StringComparison.Ordinal);
            var path = versioned ? rawPath[VersionedPrefix.Length..] : rawPath;
            foreach (var method in Methods.Where(item.ContainsKey))
            {
                operations.Add(Parse(method.ToUpperInvariant(), path, versioned, (JsonObject)item[method]!));
            }
        }

        Operations = operations;
    }

    public IReadOnlyList<OpenApiOperation> Operations { get; }

    public static OpenApiSnapshot FromJson(string json) => new((JsonObject)JsonNode.Parse(json)!);

    /// <summary>Wczytuje migawkę osadzoną w assembly (zgodną z repozytorium w chwili budowy).</summary>
    public static OpenApiSnapshot LoadEmbedded()
    {
        var assembly = typeof(OpenApiSnapshot).Assembly;
        using var stream = assembly.GetManifestResourceStream("openapi-v1.json")
            ?? throw new InvalidOperationException("Brak osadzonej migawki OpenAPI.");
        using var reader = new StreamReader(stream);
        return FromJson(reader.ReadToEnd());
    }

    private OpenApiOperation Parse(string method, string path, bool versioned, JsonObject operation)
    {
        var parameters = new List<OpenApiParameter>();
        foreach (var node in operation["parameters"] as JsonArray ?? [])
        {
            if (node is not JsonObject parameter)
            {
                continue;
            }

            var schema = Resolve(parameter["schema"], 0);
            parameters.Add(new OpenApiParameter(
                (string)parameter["name"]!,
                (string)parameter["in"]!,
                (bool?)parameter["required"] ?? false,
                schema));
        }

        string? contentType = null;
        JsonObject? bodySchema = null;
        var body = operation["requestBody"] as JsonObject;
        if (body?["content"] is JsonObject content && content.FirstOrDefault() is { Key: { } type, Value: JsonObject media })
        {
            contentType = type;
            bodySchema = Resolve(media["schema"], 0);
        }

        return new OpenApiOperation(method, path, versioned, parameters, contentType, (bool?)body?["required"] ?? false, bodySchema);
    }

    /// <summary>Rozwija <c>$ref</c> w miejscu (z ochroną przed cyklami) i normalizuje schematy liczb przekazywanych jako tekst.</summary>
    private JsonObject Resolve(JsonNode? node, int depth)
    {
        if (node is not JsonObject source)
        {
            return [];
        }

        if (source["$ref"] is JsonValue refValue && refValue.GetValue<string>() is { } reference)
        {
            var name = reference[(reference.LastIndexOf('/') + 1)..];
            return depth >= MaxSchemaDepth || _schemas[name] is not JsonObject target
                ? new JsonObject { ["type"] = "object", ["description"] = $"Schemat {name} (patrz dokumentacja API)." }
                : Resolve(target, depth + 1);
        }

        var result = new JsonObject();
        foreach (var (key, value) in source)
        {
            result[key] = key switch
            {
                "properties" when value is JsonObject props => ResolveMap(props, depth),
                "items" or "additionalProperties" when value is JsonObject => Resolve(value, depth),
                "oneOf" or "anyOf" or "allOf" when value is JsonArray array => new JsonArray(array.Select(entry => (JsonNode)Resolve(entry, depth)).ToArray()),
                _ => value?.DeepClone(),
            };
        }

        // Liczby całkowite z OpenAPI mają postać ["integer","string"] + pattern — dla agenta to po prostu integer.
        if (result["type"] is JsonArray { Count: 2 } types && types.Select(type => (string?)type).Contains("integer") && types.Select(type => (string?)type).Contains("string"))
        {
            result["type"] = "integer";
            result.Remove("pattern");
        }

        return result;
    }

    private JsonObject ResolveMap(JsonObject map, int depth)
    {
        var result = new JsonObject();
        foreach (var (key, value) in map)
        {
            result[key] = Resolve(value, depth);
        }

        return result;
    }
}
