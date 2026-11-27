using MojeKpir.Api.Bff;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Hosting;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Infrastructure;

if (args is ["seed-rules"])
{
    Environment.ExitCode = await MojeKpir.Api.Hosting.RuleSeedCommand.RunAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability();
builder.Services.AddApiDefaults(builder.Configuration);
builder.Services.AddIdentityApi(builder.Configuration);

var catalog = ModuleCatalog.Create(builder.Configuration, MojeKpir.Application.AssemblyReference.Assembly, typeof(Program).Assembly);
builder.Services.AddApplication(builder.Configuration, catalog);
builder.Services.AddInfrastructure(builder.Configuration, catalog);
builder.Services.AddEndpointsFrom(catalog.Assemblies);
MojeKpir.Application.DependencyInjection.ValidateHandlerRegistrations(builder.Services, catalog);

var app = builder.Build();

app.UseApiDefaults();
app.UseIdentityApi();
app.UseTenantContext();
app.MapBffEndpoints();
app.MapHealthEndpoints();
app.MapRegisteredEndpoints();
app.UseSpaHosting();

await app.RunAsync();

/// <summary>Punkt wejścia API; jawnie publiczny na potrzeby <c>WebApplicationFactory</c> w testach.</summary>
public partial class Program;
