using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Zalaczniki;

namespace MojeKpir.Application.Katalog;

/// <summary>
/// Moduł katalogu towarów i usług (ADR-059). Handlery, walidatory, dostawcy akcji/metadanych, hosty pól własnych, raport, kontrybutor backupu i dostawca
/// demo dochodzą ze skanowania assembly; tu tylko usługi jawne (rejestr jednostek, właściciel załączników).
/// </summary>
public sealed class KatalogModule : IModule
{
    public string Name => "Katalog";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<RejestrJednostek>();
        services.AddScoped<KatalogSlownikiKontekst>();
        services.AddScoped<IWlascicielZalacznika, PozycjaKataloguWlascicielZalacznikow>();
        services.AddScoped<IActionResourceExtension, PozycjaKataloguZalacznikiActionExtension>();
    }
}
