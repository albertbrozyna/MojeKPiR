using System.Globalization;
using MojeKpir.Application.Pojazdy;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Ewidencje przebiegu pojazdów (art. 86a ust. 7 ustawy o VAT) za okres — jeden wydruk (CSV i PDF) na pojazd z raportu <c>pojazdy.przebieg</c>.</summary>
internal sealed class PrzebiegSekcja(IPojazdRepository pojazdy) : IComplianceSection
{
    public string Code => "przebieg";

    public string LabelKey => "raport_zgodnosci.sekcja.przebieg";

    public int Order => 60;

    public string? RequiredPermission => "pojazdy.odczyt";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var lista = await pojazdy.ListAsync(null, cancellationToken).ConfigureAwait(false);
        if (lista.Count == 0)
        {
            return ComplianceSectionResult.WithEmpty("raport_zgodnosci.ostrz.brak_pojazdow");
        }

        var pominiete = new List<string>();
        var zapisane = 0;
        foreach (var pojazd in lista)
        {
            var parametry = new Dictionary<string, string?>
            {
                ["pojazd"] = pojazd.Id.Value.ToString(), ["od"] = context.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["do"] = context.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            };
            var nazwa = $"przebieg-{ComplianceNames.Safe(pojazd.NumerRejestracyjny, 20)}-{pojazd.Id.Value.ToString("N")[..8]}";
            if (await context.Raporty.WriteAsync("pojazdy.przebieg", parametry, nazwa, context.Pliki, cancellationToken).ConfigureAwait(false) is null)
            {
                pominiete.Add(pojazd.NumerRejestracyjny);
            }
            else
            {
                zapisane++;
            }
        }

        var meta = new Dictionary<string, string> { ["pojazdy"] = zapisane.ToString(CultureInfo.InvariantCulture) };
        if (pominiete.Count > 0)
        {
            meta["pominiete"] = string.Join(", ", pominiete);
        }

        return new ComplianceSectionResult(pominiete.Count == 0 ? [] : ["raport_zgodnosci.ostrz.pojazdy_pominiete"], meta);
    }
}
