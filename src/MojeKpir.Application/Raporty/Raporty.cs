using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;
using Scrutor;

namespace MojeKpir.Application.Raporty;

/// <summary>Ustawienia raportów (sekcja <c>Raporty</c>).</summary>
public sealed class RaportyOptions
{
    public const string Section = "Raporty";

    /// <summary>Maksymalna liczba wierszy wyniku (ochrona przed DoS); nadmiar jest odcinany i oznaczany <c>obcieto</c>.</summary>
    public int MaksWierszy { get; set; } = 10_000;

    /// <summary>Ile rekordów źródła wolno wczytać do jednego raportu z definicji; ponad limit raport zwraca błąd, bo suma z części danych byłaby fałszywa.</summary>
    public int MaksRekordowZrodla { get; set; } = 50_000;

    /// <summary>Ile wierszy pokazuje podgląd niezapisanego raportu.</summary>
    public int MaksWierszyPodgladu { get; set; } = 50;
}

public sealed record RaportParametrDto(
    string Nazwa, string Etykieta, string Typ, bool Wymagany, string? Domyslna, IReadOnlyList<ReportParameterOption>? Opcje, int? MaksDlugosc, decimal? Min, decimal? Max)
{
    internal static RaportParametrDto Z(ReportParameterDefinition d) => new(
        d.Name, d.Label, d.Type.ToString().ToLowerInvariant(), d.Required, d.Default, d.Options, d.MaxLength, d.Min, d.Max);
}

public sealed record RaportOpisDto(string Kod, string Nazwa, string Opis, IReadOnlyList<RaportParametrDto> Parametry, bool Wlasny = false);

public sealed record KatalogRaportowDto(IReadOnlyList<RaportOpisDto> Raporty, IReadOnlyList<string> FormatyEksportu, bool MoznaTworzyc = false);

public sealed record RaportKolumnaDto(string Klucz, string Etykieta, string Typ);

public sealed record RaportWynikDto(
    string Kod, string Nazwa, IReadOnlyList<RaportKolumnaDto> Kolumny, IReadOnlyList<IReadOnlyList<object?>> Wiersze, bool Obcieto, IReadOnlyList<object?>? Podsumowanie,
    RaportWykresDto? Wykres = null)
{
    internal static RaportWynikDto Z(string kod, string nazwa, ReportResult r) => new(
        kod, nazwa, [.. r.Columns.Select(c => new RaportKolumnaDto(c.Key, c.Label, c.Type.ToString().ToLowerInvariant()))], r.Rows, r.Truncated, r.Totals,
        r.Chart is { } w ? new RaportWykresDto(w.Categories, w.Series) : null);
}

/// <summary>Kolumny do wykresu: <paramref name="Kategorie"/> opisują oś, <paramref name="Serie"/> to wartości.</summary>
public sealed record RaportWykresDto(IReadOnlyList<string> Kategorie, IReadOnlyList<string> Serie);

/// <summary>Plik eksportu (bufor w pamięci — limit wierszy); wpis audytu wskazuje raport (<c>raport</c>/kod).</summary>
public sealed record RaportPlik(string Kod, string Nazwa, string TypTresci, byte[] Tresc) : IAuditSubject
{
    string IAuditSubject.ResourceType => "raport";

    string IAuditSubject.ResourceId => Kod;
}

internal static class RaportySupport
{
    /// <summary>Uprawnienie do pól wrażliwych w raportach (domyślnie tylko właściciel).</summary>
    public const string UprawnienieWrazliwe = "raporty.wrazliwe";

    public static Error ZaDuzoDanych => Error.BusinessRule("raporty.za_duzo_danych", "Raport obejmuje zbyt wiele danych — skróć okres.");

    public static Error Parametr(string nazwa, string komunikat) =>
        Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", new Dictionary<string, string[]> { [$"parametry.{nazwa}"] = [komunikat] });

    public static readonly Regex KodRegex = new("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static Error NieIstnieje => Error.NotFound("raporty.nie_istnieje", "Raport nie istnieje.");

    public static bool Dostepny(IReportDefinition definition, EffectivePermissions? permissions) =>
        permissions is not null && definition.IsAvailable(permissions.Has);

    /// <summary>Raport o niedostępnym uprawnieniu jest dla użytkownika „nieistniejący” (nie ujawniamy katalogu ponad uprawnienia).</summary>
    public static async Task<Result<IReportDefinition>> ZnajdzAsync(ReportCatalog catalog, string kod, EffectivePermissions? permissions, CancellationToken ct)
    {
        if (await catalog.FindAsync(kod, ct).ConfigureAwait(false) is { } definition && Dostepny(definition, permissions))
        {
            return Result<IReportDefinition>.Success(definition);
        }

        return NieIstnieje;
    }

    public static async Task<Result<ReportResult>> WykonajAsync(
        IReportDefinition definition, IReadOnlyDictionary<string, string?>? parametry, EffectivePermissions permissions, int maksWierszy, CancellationToken ct)
    {
        var values = ReportParameterBinder.Bind(definition.Parameters, parametry);
        if (values.IsFailure)
        {
            return values.Error;
        }

        var wynik = await definition.ExecuteAsync(values.Value, new ReportRunContext(maksWierszy, permissions.Has), ct).ConfigureAwait(false);
        return wynik.IsFailure || wynik.Value.Rows.Count <= maksWierszy
            ? wynik
            : wynik.Value with { Rows = [.. wynik.Value.Rows.Take(maksWierszy)], Truncated = true };
    }
}

// ---------- Katalog ----------

[RequiresPermission("raporty.odczyt")]
[AllowApiKey]
public sealed record KatalogRaportow : IQuery<KatalogRaportowDto>, ITenantScoped;

internal sealed class KatalogRaportowHandler(ReportCatalog catalog, ReportExporters exporters, ICurrentPermissions permissions)
    : IRequestHandler<KatalogRaportow, Result<KatalogRaportowDto>>
{
    public async Task<Result<KatalogRaportowDto>> Handle(KatalogRaportow request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var raporty = (await catalog.AllAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => RaportySupport.Dostepny(r, efektywne))
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .Select(r => new RaportOpisDto(r.Code, r.Name, r.Description, [.. r.Parameters.Select(RaportParametrDto.Z)], r is IDynamicReportDefinition))
            .ToList();
        // Formaty eksportu są podawane tylko użytkownikowi z uprawnieniem eksportu (UI nie pokazuje przycisków bez niego).
        IReadOnlyList<string> formaty = efektywne?.Has("raporty.eksport") == true ? [.. exporters.Formats] : Array.Empty<string>();
        return new KatalogRaportowDto(raporty, formaty, efektywne?.Has(RaportyWlasneSupport.UprawnienieWlasne) == true);
    }
}

// ---------- Wykonanie ----------

[RequiresPermission("raporty.odczyt")]
[AllowApiKey]
public sealed record WykonajRaport(string Kod, IReadOnlyDictionary<string, string?>? Parametry) : IQuery<RaportWynikDto>, ITenantScoped;

public sealed class WykonajRaportValidator : AbstractValidator<WykonajRaport>
{
    public WykonajRaportValidator()
    {
        RuleFor(x => x.Kod).NotEmpty().Matches(RaportySupport.KodRegex.ToString());
        RuleFor(x => x.Parametry).Must(p => p is null || p.Count <= 50).WithMessage("Zbyt wiele parametrów.");
    }
}

internal sealed class WykonajRaportHandler(ReportCatalog catalog, ICurrentPermissions permissions, Microsoft.Extensions.Options.IOptions<RaportyOptions> options)
    : IRequestHandler<WykonajRaport, Result<RaportWynikDto>>
{
    public async Task<Result<RaportWynikDto>> Handle(WykonajRaport request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var definition = await RaportySupport.ZnajdzAsync(catalog, request.Kod, efektywne, cancellationToken).ConfigureAwait(false);
        if (definition.IsFailure)
        {
            return definition.Error;
        }

        var wynik = await RaportySupport.WykonajAsync(definition.Value, request.Parametry, efektywne!, options.Value.MaksWierszy, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : RaportWynikDto.Z(definition.Value.Code, definition.Value.Name, wynik.Value);
    }
}

// ---------- Eksport (komenda: trafia do audytu) ----------

[RequiresPermission("raporty.eksport")]
[AllowApiKey]
public sealed record EksportujRaport(string Kod, string Format, IReadOnlyDictionary<string, string?>? Parametry) : ICommand<RaportPlik>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "raport";

    string IAuditSubject.ResourceId => Kod;
}

public sealed class EksportujRaportValidator : AbstractValidator<EksportujRaport>
{
    public EksportujRaportValidator()
    {
        RuleFor(x => x.Kod).NotEmpty().Matches(RaportySupport.KodRegex.ToString());
        RuleFor(x => x.Format).NotEmpty().MaximumLength(16);
        RuleFor(x => x.Parametry).Must(p => p is null || p.Count <= 50).WithMessage("Zbyt wiele parametrów.");
    }
}

internal sealed class EksportujRaportHandler(
    ReportCatalog catalog, ReportExporters exporters, ICurrentPermissions permissions, Microsoft.Extensions.Options.IOptions<RaportyOptions> options, TimeProvider time)
    : IRequestHandler<EksportujRaport, Result<RaportPlik>>
{
    public async Task<Result<RaportPlik>> Handle(EksportujRaport request, CancellationToken cancellationToken)
    {
        var exporter = exporters.Find(request.Format);
        if (exporter is null)
        {
            return Error.Validation("raporty.format", $"Nieznany format eksportu. Dostępne: {string.Join(", ", exporters.Formats)}.");
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var definition = await RaportySupport.ZnajdzAsync(catalog, request.Kod, efektywne, cancellationToken).ConfigureAwait(false);
        if (definition.IsFailure)
        {
            return definition.Error;
        }

        var wynik = await RaportySupport.WykonajAsync(definition.Value, request.Parametry, efektywne!, options.Value.MaksWierszy, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        using var bufor = new MemoryStream();
        exporter.Write(wynik.Value, new ReportExportInfo(definition.Value.Name, time.GetUtcNow()), bufor);
        return new RaportPlik(definition.Value.Code, $"{definition.Value.Code}-{time.GetUtcNow():yyyyMMdd-HHmmss}.{exporter.FileExtension}", exporter.ContentType, bufor.ToArray());
    }
}

// ---------- Uprawnienia, nawigacja, rejestracja ----------

internal sealed class RaportyPermissionProvider : IPermissionProvider
{
    public string Modul => "Raporty";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("raporty", "odczyt", "Katalog i uruchamianie raportów"),
        new("raporty", "eksport", "Eksport raportów do CSV/XLSX", PermissionTags.DlaAudytora),
        new("raporty", "wlasne", "Tworzenie i zmiana własnych raportów"),
        new("raporty", "firmowe", "Tworzenie i zmiana raportów firmy"),
        new("raporty", "wrazliwe", "Pola wrażliwe w raportach", PermissionTags.TylkoWlasciciel),
    ];
}

internal sealed class RaportyNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("raporty", "Raporty", "/raporty", "bar-chart", "raporty.odczyt", 42, "Raporty"),
    ];
}

public static class RaportyDependencyInjection
{
    /// <summary>Rejestr raportów, źródeł danych, metryk i eksporterów: skan assembly rdzenia i pluginów (nowy element = nowa klasa, bez edycji rejestru).</summary>
    internal static IServiceCollection AddRaportyApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<System.Reflection.Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<RaportyOptions>(configuration.GetSection(RaportyOptions.Section));
        Type[] rejestry = [typeof(IReportDefinition), typeof(IReportExporter), typeof(IReportSource), typeof(IReportProvider), typeof(IMetrykaMiesieczna)];
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableToAny(rejestry).Where(t => !typeof(IDynamicReportDefinition).IsAssignableFrom(t)), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .As(t => t.GetInterfaces().Where(i => rejestry.Contains(i)))
            .WithScopedLifetime());
        services.AddScoped<ReportCatalog>();
        services.AddScoped<ReportExporters>();
        services.AddScoped<ReportSources>();
        services.AddScoped<WykonawcaRaportu>();
        services.AddScoped<RaportyWlasneSupport>();
        return services;
    }
}
