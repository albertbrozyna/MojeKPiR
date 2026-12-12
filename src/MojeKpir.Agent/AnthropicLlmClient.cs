using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace MojeKpir.Agent;

/// <summary>
/// Opcjonalny adapter Anthropic Messages API. WYŁĄCZNIE gdy <c>Agent:Provider=Anthropic</c> i podano klucz w konfiguracji: treść rozmowy i wyniki narzędzi
/// opuszczają serwer (patrz docs/AGENT.md, uwaga o prywatności). Klucz nie jest nigdzie logowany.
/// </summary>
internal sealed class AnthropicLlmClient(HttpClient http, IOptions<AgentOptions> options) : ILlmClient
{
    public string Provider => "Anthropic";

    public string Model => options.Value.Anthropic.Model;

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var o = options.Value.Anthropic;
        if (string.IsNullOrWhiteSpace(o.ApiKey) || string.IsNullOrWhiteSpace(o.Model))
        {
            throw new InvalidOperationException("Agent:Anthropic:ApiKey i Agent:Anthropic:Model są wymagane przy Agent:Provider=Anthropic.");
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(o.BaseUrl.TrimEnd('/') + "/"), "v1/messages"))
        {
            Content = JsonContent.Create(Build(request, o)),
        };
        message.Headers.TryAddWithoutValidation("x-api-key", o.ApiKey);
        message.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        using var response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("Pusta odpowiedź API."));
    }

    internal static JsonObject Build(LlmRequest request, AnthropicOptions o)
    {
        var messages = new JsonArray();
        foreach (var m in request.Messages)
        {
            switch (m.Role)
            {
                case LlmRole.User:
                    messages.Add(new JsonObject { ["role"] = "user", ["content"] = m.Text ?? string.Empty });
                    break;
                case LlmRole.Assistant:
                    var blocks = new JsonArray();
                    if (!string.IsNullOrWhiteSpace(m.Text))
                    {
                        blocks.Add(new JsonObject { ["type"] = "text", ["text"] = m.Text });
                    }

                    foreach (var c in m.ToolCalls ?? [])
                    {
                        blocks.Add(new JsonObject { ["type"] = "tool_use", ["id"] = c.Id, ["name"] = c.Name, ["input"] = c.Arguments.DeepClone() });
                    }

                    if (blocks.Count == 0)
                    {
                        blocks.Add(new JsonObject { ["type"] = "text", ["text"] = "(brak treści)" });
                    }

                    messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = blocks });
                    break;
                default:
                    var result = new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = m.ToolCallId, ["content"] = m.Text ?? string.Empty };
                    // Kolejne wyniki narzędzi muszą trafić do jednej wiadomości użytkownika.
                    if (messages.Count > 0 && messages[^1] is JsonObject { } last && last["role"]?.GetValue<string>() == "user" && last["content"] is JsonArray existing)
                    {
                        existing.Add(result);
                    }
                    else
                    {
                        messages.Add(new JsonObject { ["role"] = "user", ["content"] = new JsonArray(result) });
                    }

                    break;
            }
        }

        return new JsonObject
        {
            ["model"] = o.Model,
            ["max_tokens"] = request.MaxOutputTokens,
            ["system"] = request.System,
            ["messages"] = messages,
            ["tools"] = new JsonArray([.. request.Tools.Select(t => (JsonNode)new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["input_schema"] = t.InputSchema.DeepClone() })]),
        };
    }

    internal static LlmResponse Parse(JsonObject json)
    {
        var text = new System.Text.StringBuilder();
        var calls = new List<LlmToolCall>();
        foreach (var block in (json["content"] as JsonArray ?? []).OfType<JsonObject>())
        {
            switch (block["type"]?.GetValue<string>())
            {
                case "text":
                    text.Append(block["text"]?.GetValue<string>());
                    break;
                case "tool_use" when block["name"]?.GetValue<string>() is { } name && block["id"]?.GetValue<string>() is { } id:
                    calls.Add(new LlmToolCall(id, name, block["input"] is JsonObject input ? (JsonObject)input.DeepClone() : []));
                    break;
            }
        }

        var usage = json["usage"] as JsonObject;
        return new LlmResponse(text.Length == 0 ? null : text.ToString(), calls, usage?["input_tokens"]?.GetValue<int>() ?? 0, usage?["output_tokens"]?.GetValue<int>() ?? 0);
    }
}
