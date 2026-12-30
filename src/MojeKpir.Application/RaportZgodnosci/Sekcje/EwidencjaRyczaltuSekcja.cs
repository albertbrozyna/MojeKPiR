using System.Globalization;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Ewidencja przychodów ryczałtowca: miesiąc po miesiącu (CSV i PDF) z raportu <c>ryczalt.ewidencja</c>; firma rozliczająca się inaczej dostaje sekcję pustą.</summary>
internal sealed class EwidencjaRyczaltuSekcja : IComplianceSection
{
    public string Code => "ryczalt";

    public string LabelKey => "raport_zgodnosci.sekcja.ryczalt";

    public int Order => 15;

    public string? RequiredPermission => "ryczalt.odczyt";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var pliki = 0;
        foreach (var (rok, miesiac) in context.Miesiace())
        {
            var parametry = new Dictionary<string, string?> { ["rok"] = rok.ToString(CultureInfo.InvariantCulture), ["miesiac"] = miesiac.ToString(CultureInfo.InvariantCulture) };
            if (await context.Raporty.WriteAsync("ryczalt.ewidencja", parametry, $"ryczalt-{rok}-{miesiac:D2}", context.Pliki, cancellationToken).ConfigureAwait(false) is not null)
            {
                pliki++;
            }
        }

        return pliki == 0
            ? ComplianceSectionResult.WithEmpty("raport_zgodnosci.ostrz.raport_niedostepny")
            : new ComplianceSectionResult([], new Dictionary<string, string> { ["miesiace"] = pliki.ToString(CultureInfo.InvariantCulture) });
    }
}
