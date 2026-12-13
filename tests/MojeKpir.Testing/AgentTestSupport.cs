using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Api.Agent;
using MojeKpir.Agent;

namespace MojeKpir.Testing;

/// <summary>
/// Model językowy sterowany skryptem: kolejka odpowiedzi (każda może być funkcją żądania). Zapisuje wszystkie żądania, więc testy sprawdzają,
/// co model „zobaczył” (np. dane oznaczone jako niezaufane). Brak odpowiedzi w skrypcie = błąd testu.
/// </summary>
public sealed class ScriptedLlmClient : ILlmClient
{
    private readonly Queue<Func<LlmRequest, LlmResponse>> _script = new();

    public string Provider => "Scripted";

    public string Model => "scripted";

    public List<LlmRequest> Requests { get; } = [];

    public void Reset()
    {
        lock (_script)
        {
            _script.Clear();
            Requests.Clear();
        }
    }

    public ScriptedLlmClient Enqueue(LlmResponse response) => Enqueue(_ => response);

    public ScriptedLlmClient Enqueue(Func<LlmRequest, LlmResponse> response)
    {
        lock (_script)
        {
            _script.Enqueue(response);
        }

        return this;
    }

    public ScriptedLlmClient Text(string text) => Enqueue(new LlmResponse(text, [], 10, 5));

    public ScriptedLlmClient Call(string name, JsonObject arguments) =>
        Enqueue(new LlmResponse(null, [new LlmToolCall("call_" + Guid.CreateVersion7().ToString("N")[^8..], name, arguments)], 10, 5));

    public ScriptedLlmClient Plan(string summary, params (string? Tool, JsonObject? Args, string Description, string Effect)[] steps) =>
        Call("propose_plan", new JsonObject
        {
            ["summary"] = summary,
            ["steps"] = new JsonArray([.. steps.Select(s =>
            {
                var step = new JsonObject { ["description"] = s.Description, ["effect"] = s.Effect };
                if (s.Tool is not null)
                {
                    step["tool"] = s.Tool;
                }

                if (s.Args is not null)
                {
                    step["arguments"] = s.Args.DeepClone();
                }

                return (JsonNode)step;
            })]),
        });

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        Func<LlmRequest, LlmResponse> next;
        lock (_script)
        {
            Requests.Add(request with { Messages = [.. request.Messages] });
            if (!_script.TryDequeue(out next!))
            {
                throw new InvalidOperationException("Skrypt modelu wyczerpany — test nie przewidział kolejnego wywołania.");
            }
        }

        return Task.FromResult(next(request));
    }
}

/// <summary>Fabryka z włączonym agentem, modelem sterowanym skryptem i transportem REST agenta kierowanym do hosta testowego.</summary>
public class AgentApiFactory : ApiFactory
{
    public ScriptedLlmClient Llm { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Agent:Enabled"] = "true",
            ["Agent:RateLimitPerMinute"] = "1000",
        }));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILlmClient>(Llm);
            services.AddSingleton<IAgentApiTransport>(new TestServerTransport(() => Server));
        });
    }

    private sealed class TestServerTransport(Func<TestServer> server) : IAgentApiTransport
    {
        public HttpClient CreateClient() => new(server().CreateHandler(), disposeHandler: false) { BaseAddress = new Uri("http://localhost/") };
    }
}
