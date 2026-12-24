using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Modules;

namespace MojeKpir.Application.Ksef;

/// <summary>Struktura faktury KSeF (etap 06a, ADR-090): sekcje pliku i sprawdzenia danych to rejestry — plugin dokłada własne tak samo.</summary>
public sealed class KsefModule : IModule
{
    public string Name => "Ksef";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(
        [
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaNaglowek>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaStrony>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaPodstawowa>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaKwoty>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaAdnotacje>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaRodzaj>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaKorekta>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaZaliczki>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaWiersze>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaPlatnosc>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaZamowienie>(),
            ServiceDescriptor.Singleton<ISekcjaFa, SekcjaFaStopka>(),
            ServiceDescriptor.Singleton<ISprawdzenieFa, SprawdzenieRodzajuFa>(),
            ServiceDescriptor.Singleton<ISprawdzenieFa, SprawdzenieStronFa>(),
            ServiceDescriptor.Singleton<ISprawdzenieFa, SprawdzenieKwotFa>(),
        ]);
        services.AddSingleton<ZapisFa>();
        services.AddSingleton<SprawdzaniePlikuFa>();
        services.AddScoped<PlikFakturyKsef>();
        services.AddScoped<IActionResourceExtension, KsefFakturyActionExtension>();
    }
}
