using MojeKpir.Api.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability();
builder.Services.AddApiDefaults(builder.Configuration);

var app = builder.Build();

app.UseApiDefaults();
app.MapHealthEndpoints();

await app.RunAsync();

/// <summary>Punkt wejścia API; jawnie publiczny na potrzeby <c>WebApplicationFactory</c> w testach.</summary>
public partial class Program;
