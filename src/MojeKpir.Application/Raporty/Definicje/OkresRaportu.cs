using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Sprawdzenie parametrów <c>od</c>/<c>do</c> wspólne dla raportów z okresem.</summary>
internal static class OkresRaportu
{
    public static Error? Sprawdz(ReportParameterValues parametry, ITranslator translator) =>
        parametry.Date("od") > parametry.Date("do") || parametry.Date("do") >= parametry.Date("od")?.AddYears(WykonawcaRaportu.MaksLatOkresu)
            ? RaportySupport.Parametr("do", translator.T("raport.okres_niepoprawny", WykonawcaRaportu.MaksLatOkresu))
            : null;
}
