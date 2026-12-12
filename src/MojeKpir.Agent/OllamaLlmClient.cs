using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace MojeKpir.Agent;

/// <summary>Adapter Ollamy (<c>/api/chat</c>, lokalny model — dane nie opuszczają serwera). Bez strumieniowania; limity z opcji agenta.</summary>
internal sealed class OllamaLlmClient(HttpClient http, IOptions<AgentOptions> options) : ILlmClient
{
    public string Provider => "Ollama";

    public string Model => options.Value.Ollama.Model;

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var o = options.Value.Ollama;
        using var response = await http.PostAsJsonAsync(new Uri(new Uri(o.BaseUrl.TrimEnd('/') + "/"), "api/chat"), Build(request, o), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("Pusta odpowiedź Ollamy.");
        return Parse(json);
    }

    internal static JsonObject Build(LlmRequest request, OllamaOptions o)
    {
        var messages = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = request.System } };
        foreach (var m in request.Messages)
        {
            var node = new JsonObject
            {
                ["role"] = m.Role switch { LlmRole.User => "user", LlmRole.Assistant => "assistant", _ => "tool" },
                ["content"] = m.Text ?? string.Empty,
            };
            if (m.ToolCalls is { Count: > 0 })
            {
                node["tool_calls"] = new JsonArray([.. m.ToolCalls.Select(c => (JsonNode)new JsonObject { ["function"] = new JsonObject { ["name"] = c.Name, ["arguments"] = c.Arguments.DeepClone() } })]);
            }

            if (m.Role == LlmRole.Tool && m.ToolName is not null)
            {
                node["tool_name"] = m.ToolName;
            }

            messages.Add(node);
        }

        var options = new JsonObject { ["num_predict"] = request.MaxOutputTokens, ["temperature"] = 0.2 };
        if (o.NumCtx > 0)
        {
            options["num_ctx"] = o.NumCtx;
        }

        return new JsonObject
        {
            ["model"] = o.Model,
            ["stream"] = false,
            ["messages"] = messages,
            ["tools"] = new JsonArray([.. request.Tools.Select(t => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["parameters"] = t.InputSchema.DeepClone() },
            })]),
            ["options"] = options,
        };
    }

    internal static LlmResponse Parse(JsonObject json)
    {
        var message = json["message"] as JsonObject ?? [];
        var calls = new List<LlmToolCall>();
        foreach (var (call, index) in (message["tool_calls"] as JsonArray ?? []).OfType<JsonObject>().Select((c, i) => (c, i)))
        {
            if (call["function"] is not JsonObject function || function["name"]?.GetValue<string>() is not { Length: > 0 } name)
            {
                continue;
            }

            // Niektóre modele zwracają argumenty jako tekst JSON.
            var arguments = function["arguments"] switch
            {
                JsonObject obj => (JsonObject)obj.DeepClone(),
                JsonValue v when v.TryGetValue<string>(out var text) && TryParse(text) is { } parsed => parsed,
                _ => [],
            };
            calls.Add(new LlmToolCall("call_" + index.ToString(CultureInfo.InvariantCulture) + "_" + Guid.CreateVersion7().ToString("N")[^8..], name, arguments));
        }

        return new LlmResponse(message["content"]?.GetValue<string>(), calls, json["prompt_eval_count"]?.GetValue<int>() ?? 0, json["eval_count"]?.GetValue<int>() ?? 0);
    }

    private static JsonObject? TryParse(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
