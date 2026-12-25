using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Cykliczne;

/// <summary>Faktury cykliczne (etap 24, ADR-104). Własna zmienna do tekstów to klasa <see cref="IZmiennaFaktury"/> zarejestrowana tak samo jak wbudowane, także w pluginie.</summary>
public sealed class CykliczneModule : IModule
{
    public string Name => "FakturyCykliczne";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<CykliczneOptions>(configuration.GetSection(CykliczneOptions.Section));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaMiesiac>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaNumerMiesiaca>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaKwartal>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaRok>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaOkres>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaOkresOd>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaOkresDo>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IZmiennaFaktury, ZmiennaNumer>());
        services.AddSingleton<RejestrZmiennych>();
        services.AddScoped<FakturaHarmonogramu>();
        services.AddScoped<HarmonogramySerwis>();
        services.AddScoped<RozliczanieTerminow>();
        services.AddScoped<WysylkaFakturyCyklicznej>();
        services.AddScoped<PowiadomieniaCykliczne>().AddScoped<PrawoAutomatu>();
        services.AddScoped<PrzebiegHarmonogramu>();
        services.AddScoped<CykliczneJobRunner>();
        services.AddScoped<IZrodloTerminowFirmy, ZrodloTerminowCyklicznych>();
        services.AddScoped<IActionResourceExtension, PowtarzanieFakturyActionExtension>();
    }
}

internal sealed class CyklicznePermissionProvider : IPermissionProvider
{
    public string Modul => "Faktury cykliczne";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("faktury-cykliczne", "odczyt", "Podgląd harmonogramów faktur cyklicznych i ich historii"),
        new("faktury-cykliczne", "edycja", "Tworzenie, zmiana, uruchamianie i wstrzymywanie harmonogramów faktur"),
        new("faktury-cykliczne", "automat", "Zgoda na wystawianie (i wysyłanie) faktur bez sprawdzania", PermissionTags.TylkoWlasciciel),
    ];
}

internal sealed class CykliczneNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items => [new("faktury-cykliczne", "Faktury cykliczne", "/faktury-cykliczne", "event_repeat", CykliczneSupport.Odczyt, 6, "Dokumenty")];
}

/// <summary>Dni, w których powstaną faktury cykliczne — jeden wpis na dzień.</summary>
internal sealed class ZrodloTerminowCyklicznych(IHarmonogramFakturRepository repo, DniWolneKatalog dni, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "faktury-cykliczne";

    public string Nazwa => translator.T("cykliczne.terminy.nazwa");

    public string UprawnienieDoSzczegolow => CykliczneSupport.Odczyt;

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken) =>
    [
        .. (await repo.AktywneAsync(@do, cancellationToken).ConfigureAwait(false))
            .SelectMany(h => h.Nadchodzace(dni.CzyWolny).TakeWhile(t => t.DataWystawienia <= @do).Where(t => t.DataWystawienia >= od).Select(t => (Dzien: t.DataWystawienia, h.Nazwa)))
            .GroupBy(x => x.Dzien).OrderBy(g => g.Key)
            .Select(g => new TerminZrodla(
                g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), translator.T("cykliczne.terminy.tytul", new Dictionary<string, object?> { ["liczba"] = g.Count() }), g.Key,
                string.Join(", ", g.Select(x => x.Nazwa).Order(StringComparer.Ordinal).Take(5)) + (g.Count() > 5 ? "…" : string.Empty), null, false, null, "/faktury-cykliczne")),
    ];
}
