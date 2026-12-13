using MojeKpir.Api.Agent;
using MojeKpir.Api.Bff;
using MojeKpir.Api.Biuro;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Hosting;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Api.Tlumaczenia;
using MojeKpir.Application;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Infrastructure;

if (args is ["seed-rules"])
{
    Environment.ExitCode = await MojeKpir.Api.Hosting.RuleSeedCommand.RunAsync();
    return;
}

// seed-demo (ADR-054): host na losowym porcie pętli zwrotnej, dane przez publiczne API, potem zakończenie.
var seedDemo = args is ["seed-demo"];
var builder = WebApplication.CreateBuilder(seedDemo ? [] : args);
if (seedDemo)
{
    builder.WebHost.UseUrls("http://127.0.0.1:0");
}

builder.Services.AddDemoHosting(builder.Configuration, runAtStartup: !seedDemo);

builder.AddObservability();
builder.Services.AddApiDefaults(builder.Configuration);
builder.Services.AddIdentityApi(builder.Configuration);

// Pluginy (osobne DLL z katalogu plugins/, ADR-045) — te same konwencje i behaviory co rdzeń.
using var bootstrapLogs = LoggerFactory.Create(logging => logging.AddSimpleConsole());
var plugins = MojeKpir.Application.Plugins.PluginLoader.Load(builder.Configuration, bootstrapLogs.CreateLogger("Plugins"));
builder.Services.AddSingleton(new MojeKpir.Application.Plugins.PluginRegistry(plugins));
var catalog = ModuleCatalog.Create(
    builder.Configuration,
    [MojeKpir.Application.AssemblyReference.Assembly, typeof(Program).Assembly, MojeKpir.Agent.AgentDependencyInjection.Assembly, .. plugins.Where(p => p.Loaded).Select(p => p.Assembly!)]);
builder.Services.AddApplication(builder.Configuration, catalog);
builder.Services.AddInfrastructure(builder.Configuration, catalog);
builder.Services.AddAgentApi(builder.Configuration, catalog);
builder.Services.AddEndpointsFrom(catalog.Assemblies);
MojeKpir.Application.DependencyInjection.ValidateHandlerRegistrations(builder.Services, catalog);

var app = builder.Build();

app.UseApiDefaults();
app.UseIdentityApi();
app.UseTenantContext();
app.UseRequestLanguage();
app.MapBffEndpoints();
app.MapBiuroBffEndpoints();
app.MapHealthEndpoints();
app.MapRegisteredEndpoints();
app.UseSpaHosting();

// seed-demo musi działać na w pełni skonfigurowanym potoku (endpointy API), inaczej publiczne API zwraca 404.
if (seedDemo)
{
    Environment.ExitCode = await MojeKpir.Api.Hosting.DemoCommand.RunAsync(app);
    return;
}

await app.RunAsync();

/// <summary>Punkt wejścia API; jawnie publiczny na potrzeby <c>WebApplicationFactory</c> w testach.</summary>
public partial class Program;
