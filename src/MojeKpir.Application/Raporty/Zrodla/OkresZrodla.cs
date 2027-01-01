namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Zakres dat zapytania: liczy się miesiąc, więc okres od połowy miesiąca obejmuje jego zapis miesięczny.</summary>
internal static class OkresZrodla
{
    public static bool WOkresie(this DateOnly miesiac, ReportSourceQuery query) =>
        miesiac.AddMonths(1) > query.From!.Value && miesiac <= query.To!.Value;

    public static bool WDniach(this DateOnly dzien, ReportSourceQuery query) => dzien >= query.From!.Value && dzien <= query.To!.Value;
}
