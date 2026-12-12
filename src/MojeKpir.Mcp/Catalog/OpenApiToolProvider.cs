using System.Text.Json;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Catalog;

/// <summary>Dane dodatkowe narzędzia z <c>tool-notes.json</c>.</summary>
public sealed record ToolNote(string? Description, McpToolKind? Kind, string? Name);

/// <summary>Generuje narzędzia z migawki OpenAPI: jedna operacja = jedno narzędzie (poza wykluczeniami, <see cref="McpExclusions"/>).</summary>
public sealed class OpenApiToolProvider : IMcpToolProvider
{
    private static readonly Lazy<IReadOnlyDictionary<string, ToolNote>> Notes = new(LoadNotes);

    public IEnumerable<IMcpTool> GetTools(McpToolBuildContext context)
    {
        foreach (var operation in context.OpenApi.Operations)
        {
            if (McpExclusions.Find(operation) is not null || operation.IsMultipart)
            {
                continue;
            }

            Notes.Value.TryGetValue(operation.Key, out var note);
            yield return new OpenApiOperationTool(operation, note);
        }
    }

    private static Dictionary<string, ToolNote> LoadNotes()
    {
        using var stream = typeof(OpenApiToolProvider).Assembly.GetManifestResourceStream("tool-notes.json")
            ?? throw new InvalidOperationException("Brak osadzonego tool-notes.json.");
        using var document = JsonDocument.Parse(stream);
        var result = new Dictionary<string, ToolNote>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.Object))
        {
            var value = property.Value;
            McpToolKind? kind = value.TryGetProperty("kind", out var kindElement)
                ? kindElement.GetString() switch
                {
                    "read" => McpToolKind.Read,
                    "write" => McpToolKind.Write,
                    "destructive" => McpToolKind.Destructive,
                    var other => throw new InvalidOperationException($"Nieznany rodzaj '{other}' w tool-notes.json."),
                }
                : null;
            result[property.Name] = new ToolNote(
                value.TryGetProperty("description", out var description) ? description.GetString() : null,
                kind,
                value.TryGetProperty("name", out var name) ? name.GetString() : null);
        }

        return result;
    }
}
