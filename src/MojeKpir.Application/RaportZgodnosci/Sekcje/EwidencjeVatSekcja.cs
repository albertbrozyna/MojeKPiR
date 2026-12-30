using System.Globalization;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Ewidencje VAT (sprzedaż i zakup) miesiąc po miesiącu — wydruk z raportu <c>vat.ewidencja</c> (art. 109 ust. 3 ustawy o VAT), CSV i PDF.</summary>
internal sealed class EwidencjeVatSekcja : IComplianceSection
{
    private static readonly string[] Rejestry = ["Sprzedaz", "Zakup"];

    public string Code => "vat";

    public string LabelKey => "raport_zgodnosci.sekcja.vat";

    public int Order => 20;

    public string? RequiredPermission => "vat.odczyt";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var pliki = 0;
        foreach (var (rok, miesiac) in context.Miesiace())
        {
            foreach (var rejestr in Rejestry)
            {
                var parametry = new Dictionary<string, string?>
                {
                    ["rejestr"] = rejestr, ["rok"] = rok.ToString(CultureInfo.InvariantCulture), ["miesiac"] = miesiac.ToString(CultureInfo.InvariantCulture),
                };
                var nazwa = $"vat-{rejestr.ToLowerInvariant()}-{rok}-{miesiac:D2}";
                if (await context.Raporty.WriteAsync("vat.ewidencja", parametry, nazwa, context.Pliki, cancellationToken).ConfigureAwait(false) is not null)
                {
                    pliki++;
                }
            }
        }

        return pliki == 0
            ? ComplianceSectionResult.WithEmpty("raport_zgodnosci.ostrz.raport_niedostepny")
            : new ComplianceSectionResult([], new Dictionary<string, string> { ["ewidencje"] = pliki.ToString(CultureInfo.InvariantCulture) });
    }
}
