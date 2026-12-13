using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Ocr;

public static class OcrDependencyInjection
{
    /// <summary>
    /// Rejestracja modułu odczytu danych z dokumentów (z <c>AddApplication</c>): silniki (<see cref="IOcrEngine"/>) i ekstraktory (<see cref="IDocumentExtractor"/>)
    /// z wszystkich assembly (rdzeń + pluginy) — nowy silnik/ekstraktor = nowa klasa, bez edycji istniejących plików. Adaptery wymagające bibliotek
    /// (warstwa tekstowa PDF, Tesseract) rejestruje <c>AddOcrInfrastructure</c>.
    /// </summary>
    internal static IServiceCollection AddOcrApplication(this IServiceCollection services, IConfiguration configuration, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Configure<OcrOptions>(configuration.GetSection(OcrOptions.Section));
        services.Scan(scan => scan
            .FromAssemblies(assemblies)
            .AddClasses(c => c.AssignableTo<IOcrEngine>(), publicOnly: false)
            .As<IOcrEngine>()
            .WithSingletonLifetime()
            .AddClasses(c => c.AssignableTo<IDocumentExtractor>(), publicOnly: false)
            .As<IDocumentExtractor>()
            .WithSingletonLifetime());
        services.TryAddSingleton<RejestrSilnikowOcr>();
        services.TryAddSingleton<RejestrEkstraktorowOcr>();
        return services;
    }
}

internal sealed class OcrPermissionProvider : IPermissionProvider
{
    public string Modul => "Ocr";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("ocr", "odczyt", "Podgląd zadań odczytu danych z dokumentów (OCR) i ich szkiców"),
        new("ocr", "zlec", "Zlecanie odczytu danych z załączników (PDF, skany)"),
        new("ocr", "akceptuj", "Akceptacja lub odrzucenie szkicu odczytu danych, powiązanie kontrahenta"),
    ];
}

/// <summary>Retencja: usuwa wynik niezaakceptowanych zadań po terminie (<c>OcrOptions.RetencjaDni</c>); zaakceptowany szkic zostaje. Idempotentna, per firma.</summary>
internal sealed partial class OcrRetencjaJob(IServiceScopeFactory scopes, IOptions<OcrOptions> options, ILogger<OcrRetencjaJob> logger) : IRecurringJob
{
    private const int Paczka = 200;

    public string Name => "ocr-retencja";

    public string CronExpression => options.Value.RetencjaCron;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> tenantIds;
        using (var scope = scopes.CreateScope())
        {
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var tenantId in tenantIds)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(tenantId), null);
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var teraz = sp.GetRequiredService<TimeProvider>().GetUtcNow();
                var wygaszone = 0;
                foreach (var z in await sp.GetRequiredService<IZadanieOcrRepository>().ListExpiredAsync(teraz, Paczka, cancellationToken).ConfigureAwait(false))
                {
                    if (z.Wygas(teraz))
                    {
                        wygaszone++;
                    }
                }

                await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                if (wygaszone > 0)
                {
                    LogWygaszone(wygaszone, tenantId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                LogBlad(ex, tenantId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Retencja OCR: usunięto wynik {Liczba} zadań firmy {TenantId}")]
    private partial void LogWygaszone(int liczba, Guid tenantId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Retencja OCR dla firmy {TenantId} zakończyła się błędem")]
    private partial void LogBlad(Exception ex, Guid tenantId);
}
