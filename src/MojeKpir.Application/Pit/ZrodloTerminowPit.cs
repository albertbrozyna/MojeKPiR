using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Pit;

/// <summary>Terminy zaliczek PIT i zeznania rocznego.</summary>
internal sealed class ZrodloTerminowPit(LiczeniePit liczenie, IBusinessCalendar kalendarz, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "pit";

    public string Nazwa => translator.T("pit.terminy.nazwa");

    public string UprawnienieDoSzczegolow => "pit.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wynik = new List<TerminZrodla>();
        var dzis = kalendarz.Today();
        for (var rok = od.Year - 1; rok <= @do.Year; rok++)
        {
            // Zaliczki za rok wypadają od lutego do stycznia następnego roku, zeznanie w kwietniu następnego roku.
            var zaliczki = await liczenie.ZaliczkiAsync(rok, @do, cancellationToken).ConfigureAwait(false);
            if (zaliczki.IsFailure)
            {
                continue;
            }

            wynik.AddRange(zaliczki.Value.Where(z => !z.Zawieszenie && z.Termin >= od && z.Termin <= @do).Select(z =>
            {
                var pozostalo = Math.Max(z.DoZaplaty - z.Zaplacono, 0m);
                return new TerminZrodla(
                    z.Okres.ToString(), translator.T("pit.terminy.zaliczka", z.Okres.ToString()), z.Termin, null, "art. 44 ust. 6 ustawy o PIT",
                    pozostalo == 0m && z.Okres.Koniec < dzis && (z.Wersje.Count > 0 || z.Zaplacono > 0m), z.Okres.Poczatek <= dzis ? pozostalo : null, $"/pit/zaliczki/{z.Okres}");
            }));
            if (rok < @do.Year && await liczenie.TerminZeznaniaAsync(rok, cancellationToken).ConfigureAwait(false) is { } zeznanie && zeznanie >= od && zeznanie <= @do)
            {
                wynik.Add(new TerminZrodla($"zeznanie:{rok}", translator.T("pit.terminy.zeznanie", rok), zeznanie, null, "art. 45 ust. 1 i 1a ustawy o PIT", Link: "/pit/zaliczki"));
            }
        }

        return wynik;
    }
}
