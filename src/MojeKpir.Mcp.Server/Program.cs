using MojeKpir.Mcp.Api;
using MojeKpir.Mcp.Hosting;
using MojeKpir.Mcp.Server;

// Konfiguracja: appsettings.json, zmienne środowiskowe (Mcp__ApiKey, Mcp__ApiBaseUrl, ...), argumenty (--Mcp:AllowWrite=true).
// Skróty zmiennych: MOJEKPIR_API_URL, MOJEKPIR_API_KEY, MOJEKPIR_ACCESS_TOKEN.
var transport = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build()["Mcp:Transport"] ?? "stdio";

if (string.Equals(transport, "http", StringComparison.OrdinalIgnoreCase))
{
    var builder = WebApplication.CreateBuilder(args);
    ApplyEnvironmentShortcuts(builder.Configuration);
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddMcpServer().WithHttpTransport().AddMojeKpirMcpTools(builder.Configuration);
    builder.Services.AddSingleton<IApiCredentialProvider, HeaderCredentialProvider>();
    builder.WebHost.UseUrls(builder.Configuration["Mcp:Urls"] ?? "http://127.0.0.1:5290");

    var app = builder.Build();
    app.MapMcp("/mcp");
    app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
    await app.RunAsync();
}
else
{
    var builder = Host.CreateApplicationBuilder(args);
    ApplyEnvironmentShortcuts(builder.Configuration);

    // stdio: stdout należy do protokołu — logi wyłącznie na stderr.
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Services.AddMcpServer().WithStdioServerTransport().AddMojeKpirMcpTools(builder.Configuration);
    await builder.Build().RunAsync();
}

static void ApplyEnvironmentShortcuts(IConfigurationManager configuration)
{
    var map = new Dictionary<string, string?>();
    foreach (var (variable, key) in new[] { ("MOJEKPIR_API_URL", "Mcp:ApiBaseUrl"), ("MOJEKPIR_API_KEY", "Mcp:ApiKey"), ("MOJEKPIR_ACCESS_TOKEN", "Mcp:AccessToken") })
    {
        if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
        {
            map[key] = value;
        }
    }

    configuration.AddInMemoryCollection(map);
}
