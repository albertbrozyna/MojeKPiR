using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Ksef.Uzgodnienie;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Application.Ksef;

/// <summary>KSeF: struktura faktury (etap 06a, ADR-090) wysyłka (etap 06b, ADR-094) i pobieranie faktur zakupu (etap 06c-1, ADR-097) oraz tryby offline (etap 06c-2, ADR-099) i uzgodnienie z księgą (etap 06c-3, ADR-101). Sekcje pliku i sprawdzenia danych to rejestry — plugin dokłada własne tak samo.</summary>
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
        services.AddScoped<NumeryKsefFaktur>();
        services.AddScoped<ZlecanieKsef>();
        services.AddScoped<KsefProcesor>();
        services.AddScoped<KsefJobRunner>();
        services.AddScoped<ObslugaOffline>();
        services.AddScoped<PilnowanieOffline>();
        services.AddScoped<StanOffline>();
        services.AddScoped<MetadaneOfflineService>();
        services.AddScoped<OfflineJobRunner>();
        services.AddScoped<IZrodloTerminowFirmy, ZrodloTerminowOffline>();
        services.AddScoped<StanImportuKsef>();
        services.AddScoped<KsefZakupyProcesor>();
        services.AddScoped<KsefZakupyJobRunner>();
        services.AddScoped<RejestrRoznicKsef>();
        services.AddScoped<UzgadnianieKsef>();
        services.AddScoped<IZrodloTerminowFirmy, ZrodloTerminowUzgodnienia>();
        services.AddOptions<KsefOptions>().Bind(configuration.GetSection(KsefOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<KsefOptions>, KsefOptionsValidator>();
        services.AddScoped<IActionResourceExtension, KsefFakturyActionExtension>();
    }
}

internal sealed class KsefPermissionProvider : IPermissionProvider
{
    public string Modul => "Ksef";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("ksef", "odczyt", "Podgląd wysyłek do KSeF, sesji, UPO i stanu połączenia"),
        new("ksef", "wysylka", "Wysyłanie faktur do KSeF, wystawianie ich w trybie offline i ponawianie wysyłek"),
        new("ksef", "import", "Pobieranie list faktur z KSeF, import faktur zakupu i ich pomijanie"),
        new("ksef", "uzgodnienia", "Wyjaśnianie różnic między KSeF a programem"),
        new("ksef", "konfiguracja", "Połączenie firmy z KSeF: środowisko, poświadczenia, certyfikat offline i komunikaty o awariach", PermissionTags.TylkoWlasciciel),
    ];
}

internal sealed class KsefNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("ksef", "KSeF", "/ksef", "cloud_upload", "ksef.odczyt", 9, "Dokumenty"),
        new("ksef-offline", "Faktury offline", "/ksef/offline", "cloud_off", "ksef.odczyt", 10, "Dokumenty"),
        new("ksef-zakupy", "Zakupy z KSeF", "/ksef/zakupy", "cloud_download", "ksef.odczyt", 11, "Dokumenty"),
        new("ksef-uzgodnienie", "Uzgodnienie z KSeF", "/ksef/uzgodnienie", "fact_check", "ksef.odczyt", 12, "Dokumenty"),
    ];
}

/// <summary>Reguły bezpieczeństwa konfiguracji: tylko https (poza adresem lokalnym) i sensowne limity. Zakaz atrapy w Production sprawdza Infrastructure.</summary>
internal sealed class KsefOptionsValidator : IValidateOptions<KsefOptions>
{
    public ValidateOptionsResult Validate(string? name, KsefOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> bledy = [];
        foreach (var s in options.Dozwolone)
        {
            var o = options.Dla(s);
            if (!Uri.TryCreate(o.AdresApi, UriKind.Absolute, out var api) || (api.Scheme != Uri.UriSchemeHttps && !api.IsLoopback))
            {
                bledy.Add($"Ksef:{s}:AdresApi musi być adresem https.");
            }

            if (!Uri.TryCreate(o.AdresQr, UriKind.Absolute, out var qr) || qr.Scheme != Uri.UriSchemeHttps)
            {
                bledy.Add($"Ksef:{s}:AdresQr musi być adresem https.");
            }
        }

        if (options.Atrapa && options.Produkcja.Dozwolone)
        {
            bledy.Add("Ksef:Atrapa nie może działać razem z dopuszczoną produkcją KSeF.");
        }

        if (options.MaksNaPrzebieg is < 1 or > 30 || options.MaksProb is < 1 or > 100 || options.TimeoutSekundy is < 5 or > 300 || options.BackoffPodstawa <= TimeSpan.Zero
            || options.BackoffMaks < options.BackoffPodstawa || options.OfflineAlarmPo < TimeSpan.Zero)
        {
            bledy.Add("Ksef: niepoprawne limity wysyłki (MaksNaPrzebieg 1–30, MaksProb 1–100, TimeoutSekundy 5–300, BackoffPodstawa ≤ BackoffMaks, OfflineAlarmPo nieujemne).");
        }

        if (options.Pobieranie is not
            {
                RozmiarStrony: >= 10 and <= 250, MaksStron: >= 1 and <= 20, MaksStronSprzedazy: >= 1 and <= 20, MaksPlikow: >= 1 and <= 60, OknoDni: >= 1 and <= 100, MaksWsteczDni: >= 1 and <= 3650, MaksProb: >= 1 and <= 100,
            } p || options.UzgodnienieDniPrzedTerminem is < 1 or > 15 || p.Kontynuacja < TimeSpan.FromMinutes(1) || p.OdstepReczny < TimeSpan.FromMinutes(1))
        {
            bledy.Add("Ksef:Pobieranie: niepoprawne limity (RozmiarStrony 10–250, MaksStron i MaksStronSprzedazy 1–20, MaksPlikow 1–60, OknoDni 1–100, MaksWsteczDni 1–3650, MaksProb 1–100, odstępy od minuty).");
        }

        return bledy.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(bledy);
    }
}
