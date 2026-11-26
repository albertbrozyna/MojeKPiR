using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MojeKpir.Application.Abstractions.Modules;

/// <summary>Moduł funkcjonalny rejestrujący własne usługi (SPEC §9.5).</summary>
public interface IModule
{
    string Name { get; }

    void AddServices(IServiceCollection services, IConfiguration configuration);
}
