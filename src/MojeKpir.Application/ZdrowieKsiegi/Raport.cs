using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.ZdrowieKsiegi;

/// <summary>„Zdrowie księgi” jako raport do pobrania: wszystkie sprawy z okresu, po jednej w wierszu. Kontrole pominięte są w osobnych wierszach z powodem.</summary>
internal sealed class ZdrowieKsiegiRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : IReportDefinition
{
    public string Code => "zdrowie-ksiegi";

    public string Name => translator.T("zdrowie.raport.nazwa");

    public string Description => translator.T("zdrowie.raport.opis");

    public string? RequiredPermission => SprawdzanieKsiag.Uprawnienie;

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("okres", translator.T("zdrowie.pole.okres"), ReportParameterType.Text, Required: true,
            Default: OkresPodatkowy.Dla(kalendarz.Today(), RodzajOkresu.Miesiac).Poprzedni().ToString(), MaxLength: 7),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        if (SprawdzanieKsiag.Okres(parameters.Text("okres")) is not { } okres)
        {
            return RaportySupport.Parametr("okres", translator.T("zdrowie.okres"));
        }

        var kontrole = await services.GetRequiredService<SprawdzanieKsiag>()
            .SprawdzAsync(okres, services.GetRequiredService<ICurrentUser>().UserId?.Value, context.HasPermission, cancellationToken).ConfigureAwait(false);
        var wiersze = new List<IReadOnlyList<object?>>();
        foreach (var k in kontrole)
        {
            var tytul = SprawdzanieKsiag.Tytul(translator, k.Kontrola.Kod);
            wiersze.AddRange(SprawdzanieKsiag.Uporzadkuj(k.Wynik?.Ustalenia ?? [])
                .Select(u => (IReadOnlyList<object?>)[tytul, translator.T($"zdrowie.poziom.{u.Poziom}"), u.Data, u.Tekst]));
            if ((k.Wynik is null ? translator.T("zdrowie.brak_uprawnienia") : k.Wynik.Uwaga) is { } uwaga)
            {
                wiersze.Add([tytul, translator.T("zdrowie.poziom.uwaga"), null, uwaga]);
            }
        }

        return new ReportResult(
            [
                new("kontrola", translator.T("zdrowie.pole.kontrola"), ReportColumnType.Text), new("poziom", translator.T("zdrowie.pole.poziom"), ReportColumnType.Text),
                new("data", translator.T("zdrowie.pole.data"), ReportColumnType.Date), new("opis", translator.T("zdrowie.pole.opis"), ReportColumnType.Text),
            ],
            wiersze);
    }
}
