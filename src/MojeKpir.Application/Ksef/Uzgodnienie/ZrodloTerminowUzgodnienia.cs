using System.Globalization;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Okresy;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

/// <summary>
/// „Uzgodnij miesiąc z KSeF” kilka dni roboczych przed terminem pliku JPK. To porządek pracy, a nie termin ustawowy, więc nie ma podstawy prawnej. Dotyczy czynnych podatników VAT
/// z połączeniem KSeF; pozycja jest wykonana, gdy zakończony miesiąc nie ma otwartych błędów, a lista zakupów z KSeF sięga jego końca.
/// </summary>
internal sealed class ZrodloTerminowUzgodnienia(
    UzgadnianieKsef uzgadnianie, VatKontekst vat, IRuleSetResolver reguly, DniWolneKatalog dniWolne, IBusinessCalendar kalendarz, ITranslator translator, IOptions<KsefOptions> options)
    : IZrodloTerminowFirmy
{
    public string Kod => "ksef-uzgodnienie";

    public string Nazwa => translator.T("ksef.terminy.uzgodnienie_nazwa");

    public string UprawnienieDoSzczegolow => "ksef.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        if (!(await uzgadnianie.SrodowiskoAsync(cancellationToken).ConfigureAwait(false)).Polaczenie)
        {
            return [];
        }

        var dzis = kalendarz.Today();
        List<TerminZrodla> wynik = [];
        for (var miesiac = new DateOnly(od.Year, od.Month, 1).AddMonths(-1); miesiac.AddMonths(1) <= @do; miesiac = miesiac.AddMonths(1))
        {
            var koniec = miesiac.AddMonths(1).AddDays(-1);
            if ((await reguly.ForAsync(miesiac, cancellationToken).ConfigureAwait(false)).Get(VatRuleKeys.Zasady) is not { IsSuccess: true, Value: var zasady })
            {
                continue;
            }

            var dzien = Wczesniej(DzienRoboczy.Przesun(zasady.Termin(OkresPodatkowy.Dla(miesiac, RodzajOkresu.Miesiac)), PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny));
            if (dzien < od || dzien > @do || await vat.CzynnyAsync(koniec, cancellationToken).ConfigureAwait(false) != true)
            {
                continue;
            }

            var okres = miesiac.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var (wykonany, opis) = (false, (string?)null);
            if (koniec < dzis)
            {
                var stan = await uzgadnianie.PoliczAsync(miesiac, koniec, true, true, cancellationToken).ConfigureAwait(false);
                var bledy = stan.Roznice.Count(r => r is { Otwarta: true, Roznica.Waga: WagaRoznicy.Blad });
                var pobrane = stan.ImportZakupow is { KompletnyO: not null } i && kalendarz.ToBusinessDate(i.Punkt) > koniec;
                (wykonany, opis) = (bledy == 0 && pobrane, bledy > 0 ? translator.T("ksef.terminy.uzgodnienie_roznice", bledy) : pobrane ? null : translator.T("ksef.terminy.uzgodnienie_bez_danych"));
            }

            wynik.Add(new TerminZrodla(
                $"uzgodnienie:{okres}", translator.T("ksef.terminy.uzgodnienie", okres), dzien, opis, null, wykonany, null,
                $"/ksef/uzgodnienie/miesiac/{okres}"));
        }

        return wynik;
    }

    private DateOnly Wczesniej(DateOnly termin)
    {
        for (var i = 0; i < options.Value.UzgodnienieDniPrzedTerminem; i++)
        {
            termin = DzienRoboczy.Przesun(termin.AddDays(-1), PrzesuniecieNaDzienRoboczy.Poprzedni, dniWolne.CzyWolny);
        }

        return termin;
    }
}
