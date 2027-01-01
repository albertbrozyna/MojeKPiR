using System.Globalization;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat.Jpk;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Okresy;

namespace MojeKpir.Application.Vat;

/// <summary>Terminy VAT (25. dzień miesiąca, art. 99 i 103) i pliku JPK_V7 za każdy miesiąc (art. 109 ust. 3b–3c), także przy rozliczeniu kwartalnym.</summary>
internal sealed class ZrodloTerminowVat(
    IVatRepository vat, VatKontekst kontekst, RozliczanieVat rozliczanie, IPlikJpkRepository pliki, IRuleSetResolver reguly, IUlgaFirmyRepository okresyFirmy, DniWolneKatalog dniWolne, IBusinessCalendar kalendarz, ITranslator translator)
    : IZrodloTerminowFirmy
{
    public string Kod => "vat";

    public string Nazwa => translator.T("vat.terminy.nazwa");

    public string UprawnienieDoSzczegolow => "vat.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wynik = new List<TerminZrodla>();
        var dzis = kalendarz.Today();
        var ulgi = await okresyFirmy.ListAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<Domain.Vat.ZapisVat>? zapisy = null;
        for (var miesiac = new DateOnly(od.Year, od.Month, 1).AddMonths(-1); miesiac.AddMonths(1) <= @do; miesiac = miesiac.AddMonths(1))
        {
            var okres = await rozliczanie.OkresAsync(miesiac, cancellationToken).ConfigureAwait(false);
            var zasady = (await reguly.ForAsync(miesiac, cancellationToken).ConfigureAwait(false)).Get(VatRuleKeys.Zasady);
            if (okres.IsFailure || zasady.IsFailure || await kontekst.CzynnyAsync(miesiac.AddMonths(1).AddDays(-1), cancellationToken).ConfigureAwait(false) != true)
            {
                continue;
            }

            var jednomiesieczny = OkresPodatkowy.Dla(miesiac, RodzajOkresu.Miesiac);
            var termin = DzienRoboczy.Przesun(zasady.Value.Termin(jednomiesieczny), PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny);
            if (termin < od || termin > @do)
            {
                continue;
            }

            // Okres rozliczeniowy zawieszony w całości nie wymaga deklaracji (art. 99 ust. 7a), chyba że są w nim zapisy do rozliczenia (ust. 7b).
            if (ZawieszenieDzialalnosci.CalyOkres(ulgi, okres.Value.Poczatek, okres.Value.Koniec)
                && (await ZapisyAsync().ConfigureAwait(false)).All(z => z.Miesiac < okres.Value.Poczatek || z.Miesiac > okres.Value.Koniec))
            {
                continue;
            }

            var kod = miesiac.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var rodzaj = okres.Value.Rodzaj == RodzajOkresu.Miesiac ? JpkV7MGenerator.KodRodzaju : JpkV7KGenerator.KodRodzaju;
            var wyslany = miesiac <= dzis && (await pliki.WyslaneAsync(rodzaj, miesiac.Year, cancellationToken).ConfigureAwait(false)).Any(p => p.DataOd == miesiac);
            wynik.Add(new TerminZrodla($"jpk:{kod}", translator.T("vat.terminy.jpk", kod), termin, null, "art. 109 ust. 3b–3c ustawy o VAT", wyslany, null, "/vat/jpk"));
            if (okres.Value.Koniec != jednomiesieczny.Koniec)
            {
                continue;
            }

            var wyliczenie = okres.Value.Poczatek <= dzis
                ? await rozliczanie.WyliczAsync(okres.Value, null, await ZapisyAsync().ConfigureAwait(false), cancellationToken).ConfigureAwait(false)
                : (Domain.SharedKernel.Results.Result<RozliczanieVat.Wyliczenie>?)null;
            var dto = wyliczenie is { IsSuccess: true } w ? w.Value.Dto : null;
            wynik.Add(new TerminZrodla(
                $"wplata:{okres.Value}", translator.T("vat.terminy.wplata", okres.Value.ToString()), termin, null, "art. 99 ust. 1–3 i art. 103 ust. 1–2 ustawy o VAT",
                dto is { Status: StatusyRozliczeniaVat.Zatwierdzone, PozostaloDoZaplaty: 0m }, dto?.PozostaloDoZaplaty, "/vat/rozliczenia"));
        }

        return wynik;

        // Zapisy całego zakresu jednym zapytaniem; początek cofnięty o kwartał, bo pierwszy okres może się zacząć wcześniej niż pierwszy miesiąc,
        // a koniec to najdalej kwartał po dzisiejszym dniu — późniejszych okresów nie wyliczamy.
        async Task<IReadOnlyList<Domain.Vat.ZapisVat>> ZapisyAsync() => zapisy ??= await vat
            .UjeteAsync(new DateOnly(od.Year, od.Month, 1).AddMonths(-3), dzis.AddMonths(3) < @do ? dzis.AddMonths(3) : @do, cancellationToken).ConfigureAwait(false);
    }
}
