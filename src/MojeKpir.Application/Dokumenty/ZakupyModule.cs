using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Moduł dokumentów zakupu (etap 05c, ADR-078): typy dokumentów, kryteria duplikatów i usługi pomocnicze; reszta dochodzi ze skanowania assembly.</summary>
public sealed class ZakupyModule : IModule
{
    public string Name => "Zakupy";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaZakupuTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, RachunekZakupuTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, ParagonZNipTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, KorektaZakupuTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, DowodWewnetrznyTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, NotaKsiegowaTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, DowodOplatyTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKryteriumDuplikatu, DuplikatNumeruKsef>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKryteriumDuplikatu, DuplikatNumeruDostawcy>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKryteriumDuplikatu, DuplikatKwoty>());
        services.TryAddScoped<ZakupyDoKsiegowania>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloDokumentowKsiegowania, ZakupyDoKsiegowania>());
        services.AddScoped<KategorieKosztowRejestr>();
        services.AddScoped<KategoriaKosztuSlownikiKontekst>();
        services.AddScoped<ZakupSlownikiKontekst>();
        services.AddScoped<WykrywaczDuplikatow>();
        services.AddScoped<KorektyZakupow>();
        services.AddScoped<ZakupyZagraniczne>();
        services.AddScoped<DowodyWewnetrzne>();
        services.AddScoped<PrzypisaniaKosztow>();
        services.AddScoped<ZakupBudowniczy>();
        services.AddScoped<ZakupOdczyt>();
    }
}
