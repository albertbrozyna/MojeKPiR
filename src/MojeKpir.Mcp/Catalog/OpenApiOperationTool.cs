using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Catalog;

/// <summary>Narzędzie wygenerowane z jednej operacji OpenAPI: argumenty → ścieżka/zapytanie/body, wywołanie przez publiczne REST API.</summary>
public sealed partial class OpenApiOperationTool : IMcpTool
{
    public const string BodyArgument = "body";
    public const string ConfirmArgument = "confirm";
    public const string IdempotencyArgument = "idempotencyKey";

    private static readonly string[] DestructiveSegments =
        ["archiwizuj", "zawies", "dezaktywuj", "zakoncz", "zatwierdz", "korekta", "uruchom", "opusc", "wygas"];

    private readonly OpenApiOperation _operation;

    public OpenApiOperationTool(OpenApiOperation operation, ToolNote? note)
    {
        _operation = operation;
        Descriptor = BuildDescriptor(operation, note);
    }

    public McpToolDescriptor Descriptor { get; }

    [GeneratedRegex(@"^[A-Za-z0-9_\-:@]+(\.[A-Za-z0-9_\-:@]+)*$")]
    private static partial Regex SafeSegment();

    public static McpToolKind KindFor(OpenApiOperation operation, ToolNote? note)
    {
        if (note?.Kind is { } explicitKind)
        {
            return explicitKind;
        }

        if (operation.Method == "GET")
        {
            return McpToolKind.Read;
        }

        var last = operation.Path.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
        return operation.Method == "DELETE" || DestructiveSegments.Contains(last, StringComparer.Ordinal)
            ? McpToolKind.Destructive
            : McpToolKind.Write;
    }

    public async ValueTask<McpToolResult> InvokeAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken)
    {
        var known = Descriptor.InputSchema["properties"]!.AsObject().Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        var unknown = arguments.Select(pair => pair.Key).Where(key => !known.Contains(key)).ToList();
        if (unknown.Count > 0)
        {
            return McpToolResult.Error($"Nieznane argumenty: {string.Join(", ", unknown)}. Dozwolone: {string.Join(", ", known)}.");
        }

        var path = _operation.Path;
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var parameter in _operation.Parameters)
        {
            var name = parameter.In == "header" ? IdempotencyArgument : parameter.Name;
            var value = arguments[name];
            if (parameter.In == "header")
            {
                continue;
            }

            if (value is null)
            {
                if (parameter.Required)
                {
                    return McpToolResult.Error($"Brak wymaganego argumentu '{name}'.");
                }

                continue;
            }

            var text = ScalarToString(value);
            if (text is null)
            {
                return McpToolResult.Error($"Argument '{name}' musi być wartością skalarną (tekst, liczba, true/false).");
            }

            if (parameter.In == "path")
            {
                if (!IsSafePathValue(text, parameter))
                {
                    return McpToolResult.Error($"Argument '{name}' ma niedozwoloną postać (oczekiwano identyfikatora bez ukośników).");
                }

                path = path.Replace("{" + parameter.Name + "}", Uri.EscapeDataString(text), StringComparison.Ordinal);
            }
            else
            {
                query[parameter.Name] = text;
            }
        }

        JsonNode? body = null;
        if (_operation.BodyContentType is not null)
        {
            body = arguments[BodyArgument]?.DeepClone();
            if (body is null && _operation.BodyRequired)
            {
                return McpToolResult.Error($"Brak wymaganego argumentu '{BodyArgument}' (obiekt JSON zgodny ze schematem).");
            }
        }

        var idempotency = (string?)arguments[IdempotencyArgument];
        var response = await context.Api.SendAsync(new HttpMethod(_operation.Method), path, query, body, idempotency, cancellationToken);
        var text2 = response.Text;
        if (response.IsSuccess)
        {
            return McpToolResult.Ok(string.IsNullOrWhiteSpace(text2) ? "OK (brak treści odpowiedzi)." : text2, response.Status);
        }

        return McpToolResult.Error($"HTTP {response.Status}\n{text2}{ApiErrorHints.Describe(response.Status, text2)}", response.Status);
    }

    private static bool IsSafePathValue(string value, OpenApiParameter parameter)
    {
        if (parameter.Schema["format"]?.GetValue<string>() == "uuid")
        {
            return Guid.TryParse(value, out _);
        }

        return value.Length <= 200 && SafeSegment().IsMatch(value);
    }

    private static string? ScalarToString(JsonNode value) => value switch
    {
        JsonValue scalar when scalar.TryGetValue<bool>(out var flag) => flag ? "true" : "false",
        JsonValue scalar when scalar.TryGetValue<long>(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
        JsonValue scalar when scalar.TryGetValue<decimal>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        JsonValue scalar when scalar.TryGetValue<string>(out var text) => text,
        _ => null,
    };

    private static McpToolDescriptor BuildDescriptor(OpenApiOperation operation, ToolNote? note)
    {
        var kind = KindFor(operation, note);
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var parameter in operation.Parameters)
        {
            if (parameter.In == "header")
            {
                if (string.Equals(parameter.Name, "Idempotency-Key", StringComparison.OrdinalIgnoreCase))
                {
                    properties[IdempotencyArgument] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Klucz idempotencji (np. UUID): ponowienie z tym samym kluczem nie zdubluje zapisu. Zalecany przy tworzeniu.",
                    };
                }

                continue;
            }

            var schema = (JsonObject)parameter.Schema.DeepClone();
            schema["description"] ??= parameter.In == "path" ? "Identyfikator w ścieżce." : "Parametr zapytania (filtr).";
            properties[parameter.Name] = schema;
            if (parameter.Required)
            {
                required.Add(parameter.Name);
            }
        }

        if (operation.BodyContentType is not null)
        {
            var schema = (JsonObject)(operation.BodySchema?.DeepClone() ?? new JsonObject { ["type"] = "object" });
            schema["description"] ??= "Treść żądania (JSON).";
            properties[BodyArgument] = schema;
            if (operation.BodyRequired)
            {
                required.Add(BodyArgument);
            }
        }

        if (kind == McpToolKind.Destructive)
        {
            properties[ConfirmArgument] = new JsonObject
            {
                ["type"] = "boolean",
                ["description"] = "Ustaw true dopiero po uzyskaniu zgody użytkownika na tę nieodwracalną/trudną do cofnięcia operację.",
            };
            required.Add(ConfirmArgument);
        }

        var schemaRoot = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
        if (required.Count > 0)
        {
            schemaRoot["required"] = required;
        }

        var name = note?.Name ?? ToolNaming.From(operation);
        var description = note?.Description ?? $"{operation.Method} /api/v1{operation.Path}.";
        description += kind switch
        {
            McpToolKind.Read => " [odczyt]",
            McpToolKind.Write => " [zapis: wymaga Mcp:AllowWrite]",
            _ => " [zapis trudny do cofnięcia: wymaga Mcp:AllowWrite i confirm=true]",
        };

        return new McpToolDescriptor(name, name, description, schemaRoot, kind, [operation.Key]);
    }
}
