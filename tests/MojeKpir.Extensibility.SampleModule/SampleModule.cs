using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;

namespace MojeKpir.Extensibility.SampleModule;

public sealed class SampleModule : IModule
{
    public string Name => "Sample";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        // Rejestracja handlerów/walidatorów/providerów idzie przez Scrutor w AddApplication (skanowanie assembly modułu);
        // tu dochodziłaby konfiguracja specyficzna dla modułu, gdyby była potrzebna.
    }
}
