using MojeKpir.Application.Raporty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Extensibility.SampleModule;

/// <summary>Raport z osobnego assembly: dowód, że nowy raport = nowa klasa (rejestr raportów skanuje assembly modułów), bez zmian w <c>src/</c>.</summary>
internal sealed class TestowyRaport : IReportDefinition
{
    public string Code => "testowy.raport";

    public string Name => "Testowy raport";

    public string Description => "Raport z modułu przykładowego.";

    public string? RequiredPermission => null;

    public IReadOnlyList<ReportParameterDefinition> Parameters { get; } =
    [
        new("ile", "Liczba wierszy", ReportParameterType.Number, Required: true, Min: 1, Max: 5),
    ];

    public Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var ile = (int)(parameters.Number("ile") ?? 1);
        IReadOnlyList<IReadOnlyList<object?>> wiersze = [.. Enumerable.Range(1, ile).Select(i => (IReadOnlyList<object?>)[i, $"wiersz {i}"])];
        Result<ReportResult> wynik = new ReportResult([new("lp", "Lp.", ReportColumnType.Whole), new("opis", "Opis", ReportColumnType.Text)], wiersze);
        return Task.FromResult(wynik);
    }
}
