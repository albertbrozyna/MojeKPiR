using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty;

/// <summary>Raport wbudowany zapisany tym samym modelem, co raport użytkownika: klasa podaje nazwę i <see cref="DefinicjaRaportu"/>, resztę robi wspólny wykonawca.</summary>
internal abstract class RaportZeZrodla(WykonawcaRaportu wykonawca) : IReportDefinition
{
    public abstract string Code { get; }

    public abstract string Name { get; }

    public abstract string Description { get; }

    public string? RequiredPermission => wykonawca.Zrodlo(Definicja.Zrodlo)?.RequiredPermission;

    public virtual IReadOnlyList<ReportParameterDefinition> Parameters =>
        wykonawca.Zrodlo(Definicja.Zrodlo)?.PeriodField is null ? [] : wykonawca.ParametryOkresu(Definicja.Okres);

    protected abstract DefinicjaRaportu Definicja { get; }

    public virtual bool IsAvailable(Func<string, bool> hasPermission)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        return RequiredPermission is { } u && hasPermission(u);
    }

    public Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken) =>
        wykonawca.WykonajAsync(Definicja, parameters, context, cancellationToken);
}
