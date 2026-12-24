using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.Pojazdy;

/// <summary>Komplet reguł pojazdów na dany dzień, z przesuwaniem terminów na dzień roboczy.</summary>
public sealed class RegulyPojazdowDostep(IRuleSetResolver reguly, DniWolneKatalog dniWolne)
{
    public async Task<Result<RegulyPojazdow>> NaDzienAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var zestaw = await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        var limity = zestaw.Get(PojazdyRuleKeys.Limity);
        var rodzaje = zestaw.Get(PojazdyRuleKeys.Rodzaje);
        var tytuly = zestaw.Get(PojazdyRuleKeys.Tytuly);
        var wydatki = zestaw.Get(PojazdyRuleKeys.Wydatki);
        var podstawy = zestaw.Get(PojazdyRuleKeys.Podstawy);
        var zasady = zestaw.Get(PojazdyRuleKeys.Zasady);
        var brak = Blad(limity) ?? Blad(rodzaje) ?? Blad(tytuly) ?? Blad(wydatki) ?? Blad(podstawy) ?? Blad(zasady);
        return brak is not null
            ? brak
            : new RegulyPojazdow(rodzaje.Value, tytuly.Value, wydatki.Value, podstawy.Value, limity.Value, zasady.Value)
            {
                DzienRoboczy = d => DzienRoboczy.Przesun(d, PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny),
            };
    }

    private static Error? Blad<T>(Result<T> r) => r.IsFailure ? r.Error : null;

    /// <summary>Limity z dnia wprowadzenia samochodu do ewidencji środków trwałych — późniejsza zmiana przepisów nie dotyczy samochodów już wprowadzonych.</summary>
    public async Task<Result<IReadOnlyList<LimitWartosciPojazdu>>> LimityAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(PojazdyRuleKeys.Limity);
}

/// <summary>Pojazd jako obiekt kosztu pozycji zakupu.</summary>
internal sealed class PojazdObiektKosztu(IPojazdRepository pojazdy, RegulyPojazdowDostep reguly, IBusinessCalendar kalendarz) : IObiektKosztu
{
    public const string KodObiektu = "pojazd";

    public string Kod => KodObiektu;

    /// <summary>Także pojazdy wycofane (na końcu) — faktura za ich używanie może przyjść później, a edycja szkicu nie może zgubić przypisania.</summary>
    public async Task<IReadOnlyList<FieldOption>> ObiektyAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        [.. (await pojazdy.ListAsync(null, cancellationToken).ConfigureAwait(false)).OrderBy(p => p.DataDo < dzien).ThenBy(p => p.Nazwa, StringComparer.CurrentCulture)
            .Select(p => new FieldOption(p.Id.Value.ToString(), p.Nazwa))];

    public async Task<IReadOnlyList<FieldOption>> WydatkiAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        await reguly.NaDzienAsync(dzien, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } r
            ? [.. r.Value.Wydatki.Select(w => new FieldOption(w.Kod, $"pojazd.wydatek.{w.Kod}"))]
            : [];

    public async Task<Result<RozliczenieKosztuObiektu>?> RozliczAsync(Guid obiektId, string wydatek, DateOnly dzien, CancellationToken cancellationToken)
    {
        if (await pojazdy.GetAsync(new PojazdId(obiektId), cancellationToken).ConfigureAwait(false) is not { } pojazd)
        {
            return null;
        }

        var r = await reguly.NaDzienAsync(dzien, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var wynik = RozliczaniePojazdu.Rozlicz(pojazd, wydatek, dzien, kalendarz.Today(), r.Value);
        return wynik.IsFailure
            ? wynik.Error
            : new RozliczenieKosztuObiektu(pojazd.Nazwa, wynik.Value.ProcentVat, wynik.Value.ProcentKup, wynik.Value.Limit, wynik.Value.Wartosc, wynik.Value.Ostrzezenia);
    }
}

/// <summary>Limit wartości samochodu osobowego dla odpisów amortyzacyjnych (art. 23 ust. 1 pkt 4 ustawy o PIT).</summary>
internal sealed class LimitAmortyzacjiPojazdu(IPojazdRepository pojazdy, RegulyPojazdowDostep reguly) : IOgraniczenieAmortyzacji
{
    private static readonly Error BrakKarty = Error.BusinessRule(
        "pojazd.brak_karty", "To samochód osobowy bez karty w module Pojazdy — odpis ujęto w całości. Dodaj pojazd i wskaż ten środek trwały, jeśli obowiązuje limit wartości.");

    private static readonly Error BrakEmisji = Error.BusinessRule(
        RozliczaniePojazdu.OstrzezenieBrakEmisji, "Brak emisji CO2 w karcie pojazdu — zastosowano najniższy limit wartości.");

    public async Task<IReadOnlyDictionary<Guid, OgraniczenieOdpisu>> DlaAsync(IReadOnlyCollection<SrodekTrwaly> srodki, DateOnly dzien, CancellationToken cancellationToken)
    {
        var wynik = new Dictionary<Guid, OgraniczenieOdpisu>();
        var obecne = await reguly.NaDzienAsync(dzien, cancellationToken).ConfigureAwait(false);
        var karty = (await pojazdy.ListAsync(null, cancellationToken).ConfigureAwait(false)).Where(p => p.SrodekTrwalyId is not null).ToDictionary(p => p.SrodekTrwalyId!.Value);
        foreach (var s in srodki)
        {
            var maKarte = karty.TryGetValue(s.Id.Value, out var pojazd);
            if (obecne.IsFailure)
            {
                if (maKarte)
                {
                    wynik[s.Id.Value] = new OgraniczenieOdpisu(Blad: obecne.Error);
                }

                continue;
            }

            if (!maKarte)
            {
                if (s.SymbolKst is { } kst && obecne.Value.Zasady.SymboleKst.Contains(kst, StringComparer.Ordinal) && s.Wartosc > obecne.Value.Limity.Min(l => l.Kwota))
                {
                    wynik[s.Id.Value] = new OgraniczenieOdpisu(Ostrzezenie: BrakKarty);
                }

                continue;
            }

            var okres = pojazd!.NaDzien(dzien);
            var bezLimitu = okres is { Sposob: SposobUzytkowania.Wylaczny } && obecne.Value.Podstawy.Any(p => p.Kod == okres.Podstawa && p.BezLimituAmortyzacji);
            if (bezLimitu || obecne.Value.Rodzaje.FirstOrDefault(r => r.Kod == pojazd.Rodzaj) is not { Osobowy: true })
            {
                continue;
            }

            var limity = await reguly.LimityAsync(s.DataWprowadzenia, cancellationToken).ConfigureAwait(false);
            if (limity.IsFailure || LimitWartosciPojazdu.Dla(limity.Value, pojazd.Naped, pojazd.EmisjaCo2) is not { } limit)
            {
                wynik[s.Id.Value] = new OgraniczenieOdpisu(
                    Blad: limity.IsFailure ? limity.Error : Error.BusinessRule("pojazd.brak_regul", "Reguły z dnia wydatku nie obejmują rodzaju lub tytułu tego pojazdu."));
                continue;
            }

            if (s.Wartosc > limit.Kwota)
            {
                var emisja = pojazd.EmisjaCo2 is null && limity.Value.Any(l => l.EmisjaPonizej is not null && l.Kwota > limit.Kwota && l.Pasuje(pojazd.Naped, 0));
                wynik[s.Id.Value] = new OgraniczenieOdpisu(limit.Kwota, Ostrzezenie: emisja ? BrakEmisji : null);
            }
        }

        return wynik;
    }
}

/// <summary>Termin złożenia VAT-26 dla pojazdów, których używanie wyłącznie w działalności wymaga tej informacji.</summary>
internal sealed class ZrodloTerminowVat26(IPojazdRepository pojazdy, RegulyPojazdowDostep reguly, IBusinessCalendar kalendarz, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "vat-26";

    public string Nazwa => translator.T("pojazd.terminy.nazwa");

    public string UprawnienieDoSzczegolow => "pojazdy.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var r = await reguly.NaDzienAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return [];
        }

        return
        [
            .. from p in await pojazdy.ListAsync(null, cancellationToken).ConfigureAwait(false)
               from o in p.Okresy
               where o.Sposob == SposobUzytkowania.Wylaczny && r.Value.Podstawy.Any(x => x.Kod == o.Podstawa && x.WymagaVat26)
               let termin = RozliczaniePojazdu.TerminVat26(o, r.Value)
               where termin >= od && termin <= @do
               select new TerminZrodla(
                   $"{p.Id.Value:N}-{o.Od:yyyyMMdd}", translator.T("pojazd.terminy.vat26", p.NumerRejestracyjny), termin, p.Nazwa, "art. 86a ust. 12 ustawy o VAT", Wykonany: o.Vat26 is not null,
                   Link: $"/pojazdy/{p.Id.Value}"),
        ];
    }
}
