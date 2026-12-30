using System.Globalization;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Podatkowa księga przychodów i rozchodów: wydruk księgi miesiąc po miesiącu (CSV i PDF) — ten sam wynik, który widzi ekran (raport <c>kpir.ksiega</c>).</summary>
internal sealed class KpirSekcja : IComplianceSection
{
    public string Code => "kpir";

    public string LabelKey => "raport_zgodnosci.sekcja.kpir";

    public int Order => 10;

    public string? RequiredPermission => "kpir.odczyt";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var wiersze = 0;
        var pliki = 0;
        foreach (var (rok, miesiac) in context.Miesiace())
        {
            var parametry = new Dictionary<string, string?>
            {
                ["rok"] = rok.ToString(CultureInfo.InvariantCulture), ["miesiac"] = miesiac.ToString(CultureInfo.InvariantCulture), ["narastajaco"] = "true",
            };
            if (await context.Raporty.WriteAsync("kpir.ksiega", parametry, $"kpir-{rok}-{miesiac:D2}", context.Pliki, cancellationToken).ConfigureAwait(false) is { } n)
            {
                wiersze += n;
                pliki++;
            }
        }

        return pliki == 0
            ? ComplianceSectionResult.WithEmpty("raport_zgodnosci.ostrz.raport_niedostepny")
            : new ComplianceSectionResult([], new Dictionary<string, string> { ["miesiace"] = pliki.ToString(CultureInfo.InvariantCulture), ["wiersze"] = wiersze.ToString(CultureInfo.InvariantCulture) });
    }
}
