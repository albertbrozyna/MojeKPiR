using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Przychody z ewidencji ryczałtu: miesiące w wierszach, stawki w kolumnach, razem i narastająco.</summary>
internal sealed class RyczaltPrzychodyRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : RaportRoczny(kalendarz, translator)
{
    public override string Code => "ryczalt.przychody";

    public override string? RequiredPermission => "ryczalt.odczyt";

    protected override async Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        var wpisy = await services.GetRequiredService<IEwidencjaPrzychodowRepository>().ZaksiegowaneAsync(rok, ct).ConfigureAwait(false);
        var stawki = wpisy.SelectMany(w => w.Kolumny.Keys).Distinct(StringComparer.Ordinal)
            .OrderByDescending(s => decimal.Parse(s.Replace('_', '.'), CultureInfo.InvariantCulture)).ToList();
        var wiersze = new List<IReadOnlyList<object?>>();
        var narastajaco = 0m;
        for (var m = 1; m <= OstatniMiesiac(rok, wpisy.Count == 0 ? 0 : wpisy.Max(w => w.Miesiac)); m++)
        {
            var miesiac = wpisy.Where(w => w.Miesiac == m).ToList();
            var razem = miesiac.Sum(w => w.Razem);
            narastajaco += razem;
            wiersze.Add([Miesiac(rok, m), .. stawki.Select(s => (object?)Suma(miesiac, s)), razem, narastajaco]);
        }

        return new ReportResult(
            [
                Tekst("miesiac"), .. stawki.Select(s => new ReportColumn($"stopa_{s}", Translator.T($"ryczalt.kolumna.{s}"), ReportColumnType.Money)),
                Kwota("razem"), Kwota("narastajaco"),
            ],
            wiersze, Totals: [null, .. stawki.Select(s => (object?)Suma(wpisy, s)), narastajaco, null],
            Chart: new ReportChart(["miesiac"], ["razem"]));
    }

    private static decimal Suma(IReadOnlyList<WpisEwidencji> wpisy, string stawka) => wpisy.Sum(w => w.Kolumny.GetValueOrDefault(stawka));
}
