using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Wyciagi.Parowanie;
using MojeKpir.Application.Wyciagi.Parsing;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi;

public static class WyciagiDependencyInjection
{
    /// <summary>
    /// Rejestracja modułu wyciągów (z <c>AddApplication</c>): parsery z wszystkich assembly (rdzeń + pluginy) — nowy bank/format = nowa klasa
    /// <see cref="IStatementParser"/>, bez edycji istniejących plików.
    /// </summary>
    internal static IServiceCollection AddWyciagiApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<WyciagiOptions>(configuration.GetSection(WyciagiOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableTo<IStatementParser>(), publicOnly: false)
            .As<IStatementParser>()
            .WithSingletonLifetime());

        // Reguły i cele parowania (ADR-092) tak samo: nowa klasa, także z pluginu, bez edycji istniejących.
        services.Scan(scan => scan.FromAssemblies(assemblies).AddClasses(c => c.AssignableTo<IMatchingRule>(), publicOnly: false).As<IMatchingRule>().WithSingletonLifetime());
        services.Scan(scan => scan.FromAssemblies(assemblies).AddClasses(c => c.AssignableTo<ICelDopasowania>(), publicOnly: false).As<ICelDopasowania>().WithScopedLifetime());
        services.AddScoped<RejestrParowania>();
        services.AddScoped<SilnikParowania>();
        services.AddScoped<RejestrParserowWyciagow>();
        services.AddScoped<AnalizatorWyciagow>();
        services.AddScoped<WyciagiAnalizaKontekst>();

        // Plik źródłowy wyciągu jako załącznik właściciela „wyciag” (moduł załączników; nowy typ właściciela = nowa klasa).
        services.AddScoped<ImportWyciaguWlascicielZalacznikow>();
        services.AddScoped<IWlascicielZalacznika>(sp => sp.GetRequiredService<ImportWyciaguWlascicielZalacznikow>());
        return services;
    }
}

internal sealed class ImportWyciaguWlascicielZalacznikow(IImportWyciaguRepository importy) : IWlascicielZalacznika
{
    public string Typ => WyciagiSupport.TypWlasciciela;

    public string Nazwa => "Import wyciągu bankowego";

    public string UprawnienieOdczytu => "wyciagi.odczyt";

    public string UprawnienieZapisu => "wyciagi.import";

    public IReadOnlySet<string> DozwoloneTypyTresci { get; } = new HashSet<string>(
        [MagicBytesDetector.Text, MagicBytesDetector.Xml], StringComparer.Ordinal);

    public async Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken) =>
        await importy.GetAsync(new ImportWyciaguId(id), cancellationToken).ConfigureAwait(false) is not null;

    public async Task<string?> EtykietaAsync(Guid id, CancellationToken cancellationToken) =>
        (await importy.GetAsync(new ImportWyciaguId(id), cancellationToken).ConfigureAwait(false))?.NazwaPliku;

    public string? SciezkaUi(Guid id) => "/wyciagi";

    /// <summary>Wyciąg jest dokumentem księgowym: retencja liczy się od końca okresu wyciągu.</summary>
    public async Task<IReadOnlyList<DateOnly>> DatyDokumentowAsync(Guid id, CancellationToken cancellationToken) =>
        await importy.GetAsync(new ImportWyciaguId(id), cancellationToken).ConfigureAwait(false) is { } import ? [import.OkresDo] : [];
}

internal sealed class WyciagiPermissionProvider : IPermissionProvider
{
    public string Modul => "Wyciagi";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("wyciagi", "odczyt", "Podgląd importów wyciągów, transakcji bankowych i profili CSV"),
        new("wyciagi", "import", "Import i wycofanie wyciągów bankowych, zarządzanie profilami CSV"),
        new("wyciagi", "dopasuj", "Dopasowywanie transakcji bankowych do rozrachunków i wpłat, pomijanie, cofanie i ustawienia parowania"),
    ];
}

internal sealed class WyciagiNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("wyciagi", "Wyciągi bankowe", "/wyciagi", "account_balance", "wyciagi.odczyt", 35, "Dane"),
        new("parowanie", "Parowanie przelewów", "/wyciagi/parowanie", "join_inner", "wyciagi.dopasuj", 36, "Dane"),
    ];
}
