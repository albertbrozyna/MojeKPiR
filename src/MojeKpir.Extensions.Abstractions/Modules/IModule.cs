using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// Przestrzeń nazw zachowana dla zgodności źródłowej (ADR-045); typ mieszka w assembly MojeKpir.Extensions.Abstractions.
namespace MojeKpir.Application.Abstractions.Modules;

/// <summary>Moduł funkcjonalny rejestrujący własne usługi (SPEC §9.5).</summary>
public interface IModule
{
    string Name { get; }

    void AddServices(IServiceCollection services, IConfiguration configuration);
}
