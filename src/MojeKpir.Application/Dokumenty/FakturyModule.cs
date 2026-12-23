using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;

namespace MojeKpir.Application.Dokumenty;

/// <summary>
/// Moduł faktur sprzedaży VAT (etap 05a-2, ADR-073). Handlery, walidatory, akcje, metadane, układy, pola własne i reguły dochodzą ze skanowania assembly;
/// tu rejestr typów dokumentów (nowy typ = nowa implementacja <see cref="IDocumentTypeDefinition"/> rejestrowana tak samo, także w pluginie) i usługi pomocnicze.
/// </summary>
public sealed class FakturyModule : IModule
{
    public string Name => "Faktury";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaVatTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaKorygujacaTypDokumentu>());
        services.TryAddSingleton<RejestrTypowDokumentow>();
        services.AddScoped<KursFakturyService>();
        services.AddScoped<FakturaBudowniczy>();
        services.AddScoped<FakturaSlownikiKontekst>();
    }
}
