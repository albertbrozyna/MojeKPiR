using MojeKpir.Application.Firmy;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Jpk;

namespace MojeKpir.Application.Ryczalt.Jpk;

/// <summary>Termin przesłania JPK_EWP: dzień zeznania PIT-28, od pierwszego roku obowiązku firmy.</summary>
internal sealed class ZrodloTerminowJpkEwp(LiczenieRyczaltu liczenie, IPlikJpkRepository pliki, IFirmaRepository firmy, IRuleSetResolver reguly, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "ryczalt-jpk";

    public string Nazwa => translator.T("ryczalt.terminy.jpk_nazwa");

    public string UprawnienieDoSzczegolow => "jpk.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wynik = new List<TerminZrodla>();
        for (var rok = od.Year - 1; rok < @do.Year; rok++)
        {
            if (await liczenie.TerminZeznaniaAsync(rok, cancellationToken).ConfigureAwait(false) is not { } termin || termin < od || termin > @do
                || !await ObowiazekAsync(rok, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var zWykazem = (await reguly.ForAsync(new DateOnly(rok, 12, 31), cancellationToken).ConfigureAwait(false)).Get(SrodkiTrwale.Jpk.ZwolnienieJpkStRuleKeys.Zwolnienie).IsFailure;
            var wyslany = (await pliki.WyslaneAsync(JpkEwpGenerator.KodRodzaju, rok, cancellationToken).ConfigureAwait(false)).Any(p => p.CelZlozenia != CelZlozeniaJpk.NaZadanie);
            wynik.Add(new TerminZrodla(
                $"jpk-ewp:{rok}", translator.T("ryczalt.terminy.jpk", rok), termin, translator.T(zWykazem ? "ryczalt.terminy.jpk_opis" : "ryczalt.terminy.jpk_opis_bez_wykazu"), "art. 15 ust. 12 ustawy o ryczałcie", wyslany, null, "/ewidencja-przychodow/jpk"));
        }

        return wynik;
    }

    private async Task<bool> ObowiazekAsync(int rok, CancellationToken ct)
    {
        var regula = (await reguly.ForAsync(new DateOnly(rok, 12, 31), ct).ConfigureAwait(false)).Get(JpkEwpRuleKeys.Jpk);
        return regula.IsSuccess
            && ObowiazekRocznegoJpk.Obejmuje(await firmy.GetAsync(ct).ConfigureAwait(false), rok, regula.Value.PierwszyRokVatMiesieczny, regula.Value.PierwszyRokPozostali);
    }
}
