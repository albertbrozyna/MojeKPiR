using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Kpir.Autoksiegowanie;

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
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaZaliczkowaTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaKoncowaTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, ProformaTypDokumentu>());
        services.TryAddSingleton<RejestrTypowDokumentow>();
        services.TryAddScoped<FakturyDoKsiegowania>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloDokumentowKsiegowania, FakturyDoKsiegowania>());
        services.AddScoped<ZaliczkiZamowieniaService>();
        services.AddScoped<SzkicZDokumentu>();
        services.AddScoped<KursFakturyService>();
        services.AddScoped<FakturaBudowniczy>();
        services.AddScoped<FakturaSlownikiKontekst>();
    }
}
