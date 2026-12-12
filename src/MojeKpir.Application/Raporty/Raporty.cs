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
}

public sealed record RaportParametrDto(
    string Nazwa, string Etykieta, string Typ, bool Wymagany, string? Domyslna, IReadOnlyList<ReportParameterOption>? Opcje, int? MaksDlugosc, decimal? Min, decimal? Max)
{
    internal static RaportParametrDto Z(ReportParameterDefinition d) => new(
        d.Name, d.Label, d.Type.ToString().ToLowerInvariant(), d.Required, d.Default, d.Options, d.MaxLength, d.Min, d.Max);
}

public sealed record RaportOpisDto(string Kod, string Nazwa, string Opis, IReadOnlyList<RaportParametrDto> Parametry);

public sealed record KatalogRaportowDto(IReadOnlyList<RaportOpisDto> Raporty, IReadOnlyList<string> FormatyEksportu);

public sealed record RaportKolumnaDto(string Klucz, string Etykieta, string Typ);

public sealed record RaportWynikDto(
    string Kod, string Nazwa, IReadOnlyList<RaportKolumnaDto> Kolumny, IReadOnlyList<IReadOnlyList<object?>> Wiersze, bool Obcieto, IReadOnlyList<object?>? Podsumowanie);

/// <summary>Plik eksportu (bufor w pamięci — limit wierszy); wpis audytu wskazuje raport (<c>raport</c>/kod).</summary>
public sealed record RaportPlik(string Kod, string Nazwa, string TypTresci, byte[] Tresc) : IAuditSubject
{
    string IAuditSubject.ResourceType => "raport";

    string IAuditSubject.ResourceId => Kod;
}

internal static class RaportySupport
{
    public static readonly Regex KodRegex = new("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static Error NieIstnieje => Error.NotFound("raporty.nie_istnieje", "Raport nie istnieje.");

    public static bool Dostepny(IReportDefinition definition, EffectivePermissions? permissions) =>
        permissions is not null && (definition.RequiredPermission is null || permissions.Has(definition.RequiredPermission));

    /// <summary>Raport o niedostępnym uprawnieniu jest dla użytkownika „nieistniejący” (nie ujawniamy katalogu ponad uprawnienia).</summary>
    public static Result<IReportDefinition> Znajdz(ReportCatalog catalog, string kod, EffectivePermissions? permissions)
    {
        if (catalog.Find(kod) is { } definition && Dostepny(definition, permissions))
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
            : new ReportResult(wynik.Value.Columns, [.. wynik.Value.Rows.Take(maksWierszy)], true, wynik.Value.Totals);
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
        var raporty = catalog.All
            .Where(r => RaportySupport.Dostepny(r, efektywne))
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .Select(r => new RaportOpisDto(r.Code, r.Name, r.Description, [.. r.Parameters.Select(RaportParametrDto.Z)]))
            .ToList();
        // Formaty eksportu są podawane tylko użytkownikowi z uprawnieniem eksportu (UI nie pokazuje przycisków bez niego).
        IReadOnlyList<string> formaty = efektywne?.Has("raporty.eksport") == true ? [.. exporters.Formats] : Array.Empty<string>();
        return new KatalogRaportowDto(raporty, formaty);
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
        var definition = RaportySupport.Znajdz(catalog, request.Kod, efektywne);
        if (definition.IsFailure)
        {
            return definition.Error;
        }

        var wynik = await RaportySupport.WykonajAsync(definition.Value, request.Parametry, efektywne!, options.Value.MaksWierszy, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : new RaportWynikDto(
                definition.Value.Code, definition.Value.Name, [.. wynik.Value.Columns.Select(c => new RaportKolumnaDto(c.Key, c.Label, c.Type.ToString().ToLowerInvariant()))],
                wynik.Value.Rows, wynik.Value.Truncated, wynik.Value.Totals);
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
        var definition = RaportySupport.Znajdz(catalog, request.Kod, efektywne);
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
    ];
}

internal sealed class RaportyNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("raporty", "Raporty", "/raporty", "bar-chart", "raporty.odczyt", 10, "Raporty"),
    ];
}

public static class RaportyDependencyInjection
{
    /// <summary>Rejestr raportów i eksporterów: skan assembly rdzenia i pluginów (nowy raport/eksporter = nowa klasa, bez edycji rejestru).</summary>
    internal static IServiceCollection AddRaportyApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<System.Reflection.Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<RaportyOptions>(configuration.GetSection(RaportyOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableToAny(typeof(IReportDefinition), typeof(IReportExporter)), publicOnly: false)
            .UsingRegistrationStrategy(RegistrationStrategy.Append)
            .As(t => t.GetInterfaces().Where(i => i == typeof(IReportDefinition) || i == typeof(IReportExporter)))
            .WithScopedLifetime());
        services.AddScoped<ReportCatalog>();
        services.AddScoped<ReportExporters>();
        return services;
    }
}
