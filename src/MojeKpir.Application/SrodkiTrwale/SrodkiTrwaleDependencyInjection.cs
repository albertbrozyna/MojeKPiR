using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Modules;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>Serwisy ewidencji środków trwałych współdzielone przez naliczanie odpisów i koszt zbycia (ADR-111).</summary>
public sealed class SrodkiTrwaleModule : IModule
{
    public string Name => "SrodkiTrwale";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ZapisKosztowSrodkow>();
    }
}
