using System.Globalization;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Zus;

/// <summary>Terminy składek ZUS (deklaracja i wpłata) i rocznego rozliczenia składki zdrowotnej.</summary>
internal sealed class ZrodloTerminowZus(LiczenieZus liczenie, IBusinessCalendar kalendarz, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "zus";

    public string Nazwa => translator.T("zus.terminy.nazwa");

    public string UprawnienieDoSzczegolow => "zus.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wynik = new List<TerminZrodla>();
        var dzis = kalendarz.Today();
        var stan = await liczenie.StanAsync(cancellationToken).ConfigureAwait(false);
        for (var miesiac = new DateOnly(od.Year, od.Month, 1).AddMonths(-1); miesiac.AddMonths(1) <= @do; miesiac = miesiac.AddMonths(1))
        {
            var r = await liczenie.MiesiacAsync(miesiac, cancellationToken).ConfigureAwait(false);
            // Za miesiąc zawieszony w całości nie ma deklaracji ani składek (art. 36a ust. 3).
            if (r.IsFailure || r.Value.Termin < od || r.Value.Termin > @do || (r.Value.Zawieszony && stan.Skladki.All(s => s.Miesiac != miesiac)))
            {
                continue;
            }

            var kod = miesiac.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var zatwierdzone = stan.Skladki.LastOrDefault(s => s.Miesiac == miesiac);
            var zaplacono = stan.Platnosci.Where(p => p.Miesiac == miesiac && p.Rodzaj == Domain.Zus.RodzajPlatnosciZus.Skladki).Sum(p => p.Kwota);
            var pozostalo = Math.Max(r.Value.Kwoty.Razem - zaplacono, 0m);
            wynik.Add(new TerminZrodla(
                kod, translator.T("zus.terminy.skladki", kod), r.Value.Termin, null, "art. 47 ust. 1 ustawy o systemie ubezpieczeń społecznych",
                pozostalo == 0m && (zatwierdzone is not null || zaplacono > 0m), miesiac <= dzis ? pozostalo : null, $"/zus/skladki/{kod}"));
        }

        for (var rok = od.Year - 1; rok < @do.Year; rok++)
        {
            var r = await liczenie.RokAsync(rok, dzis, cancellationToken).ConfigureAwait(false);
            if (r.IsSuccess && r.Value.Termin >= od && r.Value.Termin <= @do)
            {
                wynik.Add(new TerminZrodla(
                    $"roczne:{rok}", translator.T("zus.terminy.roczne", rok), r.Value.Termin, null, "art. 81 ust. 2i–2l ustawy o świadczeniach opieki zdrowotnej", Link: "/zus/skladki"));
            }
        }

        return wynik;
    }
}
