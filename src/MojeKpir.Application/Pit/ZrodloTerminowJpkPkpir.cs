using MojeKpir.Application.Firmy;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.SrodkiTrwale.Jpk;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Jpk;

namespace MojeKpir.Application.Pit;

/// <summary>Termin przesłania JPK_PKPIR: dzień zeznania PIT na skali albo podatku liniowym, od pierwszego roku obowiązku firmy.</summary>
internal sealed class ZrodloTerminowJpkPkpir(LiczeniePit liczenie, IPlikJpkRepository pliki, IFirmaRepository firmy, IRuleSetResolver reguly, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "kpir-jpk";

    public string Nazwa => translator.T("pit.terminy.jpk_nazwa");

    public string UprawnienieDoSzczegolow => "jpk.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wynik = new List<TerminZrodla>();
        for (var rok = od.Year - 1; rok < @do.Year; rok++)
        {
            var zestaw = await reguly.ForAsync(new DateOnly(rok, 12, 31), cancellationToken).ConfigureAwait(false);
            var regula = zestaw.Get(KpirJpkRuleKeys.Obowiazek);
            if (regula.IsFailure
                || !ObowiazekRocznegoJpk.Obejmuje(await firmy.GetAsync(cancellationToken).ConfigureAwait(false), rok, regula.Value.PierwszyRokVatMiesieczny, regula.Value.PierwszyRokPozostali)
                || await liczenie.TerminZeznaniaAsync(rok, cancellationToken).ConfigureAwait(false) is not { } termin || termin < od || termin > @do)
            {
                continue;
            }

            var opis = zestaw.Get(ZwolnienieJpkStRuleKeys.Zwolnienie).IsFailure ? "pit.terminy.jpk_opis" : "pit.terminy.jpk_opis_bez_ewidencji";
            var wyslany = (await pliki.WyslaneAsync(PkpirJpkGenerator.KodRodzaju, rok, cancellationToken).ConfigureAwait(false)).Any(p => p.CelZlozenia != CelZlozeniaJpk.NaZadanie);
            wynik.Add(new TerminZrodla($"jpk-pkpir:{rok}", translator.T("pit.terminy.jpk", rok), termin, translator.T(opis), "art. 24a ust. 1e ustawy o PIT", wyslany, null, "/kpir/jpk"));
        }

        return wynik;
    }
}
