using MojeKpir.Application.Firmy;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Jpk;

/// <summary>
/// Generator JPK_PKPIR (3) — pierwsza rodzina w rejestrze <see cref="IJpkGenerator"/>. Zbiera dane księgi, spisów, firmy i reguł (wzór z mapowaniem K_n,
/// rozliczenie roczne, reguła <c>kpir.jpk_pkpir</c>), liczy węzeł PKPIRInfo wg objaśnienia 22 wzoru i przekazuje całość czystemu budowniczemu XML.
/// Roczny (cel 1 i 2) wymaga zamkniętych wszystkich miesięcy roku i pustego bufora; „na żądanie” (cel 0) — dowolnego okresu w obrębie roku (BACKLOG P-10).
/// </summary>
internal sealed class PkpirJpkGenerator(
    IRuleSetResolver reguly, IFirmaRepository firmy, IWpisKpirRepository wpisy, ISpisZNaturyRepository spisy, IOkresKpirRepository okresy, TimeProvider time) : IJpkGenerator
{
    public const string KodRodzaju = "PKPIR";

    public string Rodzaj => KodRodzaju;

    public string KodSchematu => "PKPIR/3";

    public async Task<Result<WynikGeneracjiJpk>> GenerujAsync(ZadanieJpk zadanie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zadanie);
        var rok = zadanie.DataOd.Year;
        var pelnyRok = zadanie.DataOd == new DateOnly(rok, 1, 1) && zadanie.DataDo == new DateOnly(rok, 12, 31);
        if (zadanie.CelZlozenia != CelZlozeniaJpk.NaZadanie && !pelnyRok)
        {
            return Error.Validation("kpir.jpk_cel_okres", "Roczny JPK_PKPIR (złożenie, korekta) obejmuje cały rok podatkowy od 1 stycznia do 31 grudnia.");
        }

        var konfiguracja = await KonfiguracjaAsync(zadanie.DataOd, zadanie.DataDo, cancellationToken).ConfigureAwait(false);
        if (konfiguracja.IsFailure)
        {
            return konfiguracja.Error;
        }

        var (wzor, regula, rozliczenie) = konfiguracja.Value;
        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (firma?.Nip is not { } nipTekst || Nip.Create(nipTekst) is not { IsSuccess: true } nip)
        {
            return Error.BusinessRule("kpir.jpk_brak_nip", "Profil firmy nie ma NIP — uzupełnij dane firmy przed wygenerowaniem JPK_PKPIR.");
        }

        var ostrzezenia = new List<OstrzezenieJpk>();
        var stanOkresow = await SprawdzOkresyAsync(zadanie, rok, ostrzezenia, cancellationToken).ConfigureAwait(false);
        if (stanOkresow.IsFailure)
        {
            return stanOkresow.Error;
        }

        var zapisy = (await wpisy.ZaksiegowaneAsync(rok, zadanie.DataDo.Month, cancellationToken).ConfigureAwait(false))
            .Where(w => w.DataZdarzenia >= zadanie.DataOd && w.DataZdarzenia <= zadanie.DataDo)
            .OrderBy(w => w.Lp)
            .ToList();
        var kandydaci = await spisy.ZatwierdzoneAsync(rok - 1, rok, cancellationToken).ConfigureAwait(false);
        var poczatkowy = RozliczenieRoczneKpirSupport.Wybierz(rozliczenie.RemanentPoczatkowy, kandydaci, rok)?.WartoscSpisu ?? 0m;
        var koncowy = RozliczenieRoczneKpirSupport.Wybierz(rozliczenie.RemanentKoncowy, kandydaci, rok)?.WartoscSpisu ?? 0m;
        if (RozliczenieRoczneKpirSupport.Wybierz(rozliczenie.RemanentPoczatkowy, kandydaci, rok) is null)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.brak_spisu_poczatkowego"));
        }

        if (zadanie.DataDo == new DateOnly(rok, 12, 31) && RozliczenieRoczneKpirSupport.Wybierz(rozliczenie.RemanentKoncowy, kandydaci, rok) is null)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.brak_spisu_koncowego"));
        }

        decimal Suma(string kod) => zapisy.Sum(z => z.Kwoty.GetValueOrDefault(kod));
        var dochod = RozliczenieRoczne.ObliczDochod(
            Suma(rozliczenie.PolePrzychodu), zadanie.DataOd == new DateOnly(rok, 1, 1) ? poczatkowy : 0m, Suma(rozliczenie.PoleZakupuTowarow),
            Suma(rozliczenie.PoleKosztowUbocznych), zadanie.DataDo == new DateOnly(rok, 12, 31) ? koncowy : 0m, Suma(rozliczenie.PoleWydatkow),
            zadanie.WynagrodzeniaWNaturze);
        if (!pelnyRok)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.okres_niepelny"));
        }

        var spisyWCiaguRoku = kandydaci
            .Where(s => s.Rok == rok && s.DataSpisu >= zadanie.DataOd && s.DataSpisu <= zadanie.DataDo && regula.PrzyczynySpisowWCiaguRoku.Contains(s.Przyczyna))
            .Select(s => new SpisWCiaguRoku(s.DataSpisu, s.WartoscSpisu))
            .ToList();

        var kontakt = Kontakt(firma.Email, firma.Telefon, ostrzezenia);
        var wynik = PkpirJpkBudowniczy.Zbuduj(new WejscieJpkPkpir(
            wzor, regula, zapisy, spisyWCiaguRoku, new InfoPkpir(poczatkowy, koncowy, dochod.KosztyUzyskaniaPrzychodu, dochod.Dochod),
            new PodmiotJpk(nip.Value.Value, kontakt.Email, kontakt.Telefon, zadanie.Podatnik), zadanie.CelZlozenia, zadanie.DataOd, zadanie.DataDo, time.GetUtcNow()));
        return wynik.IsFailure ? wynik.Error : wynik.Value with { Ostrzezenia = [.. ostrzezenia, .. wynik.Value.Ostrzezenia] };
    }

    /// <summary>Wzór z mapowaniem JPK (ten sam przez cały okres), reguła generowania i reguła rozliczenia rocznego na koniec okresu.</summary>
    private async Task<Result<(WzorKpir Wzor, RegulaJpkPkpir Regula, RozliczenieRoczneKpir Rozliczenie)>> KonfiguracjaAsync(DateOnly od, DateOnly @do, CancellationToken ct)
    {
        var wzorOd = await KsiegaKpirSupport.WzorAsync(reguly, od, ct).ConfigureAwait(false);
        var wzorDo = await KsiegaKpirSupport.WzorAsync(reguly, @do, ct).ConfigureAwait(false);
        if (wzorOd.IsFailure || wzorDo.IsFailure)
        {
            return wzorOd.IsFailure ? wzorOd.Error : wzorDo.Error;
        }

        if (wzorOd.Value.Wersja != wzorDo.Value.Wersja)
        {
            return Error.BusinessRule("kpir.jpk_zmiana_wzoru", "W okresie zmienia się wzór księgi — wygeneruj osobno JPK dla każdej części okresu.")
                .WithArgs(("od", od.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (wzorDo.Value.StrukturaJpk is null)
        {
            return Error.BusinessRule("kpir.jpk_brak_mapowania", "Wzór księgi obowiązujący w tym okresie nie ma mapowania na JPK_PKPIR.")
                .WithArgs(("wzor", wzorDo.Value.Wersja));
        }

        var zestaw = await reguly.ForAsync(@do, ct).ConfigureAwait(false);
        var regula = zestaw.Get(KpirJpkRuleKeys.Pkpir);
        var przyczyny = zestaw.Get(KpirRuleKeys.PrzyczynySpisuZNatury);
        if (regula.IsFailure || przyczyny.IsFailure)
        {
            return regula.IsFailure ? regula.Error : przyczyny.Error;
        }

        var poprawna = regula.Value.Waliduj(wzorDo.Value, przyczyny.Value);
        if (poprawna.IsFailure)
        {
            return poprawna.Error;
        }

        var rozliczenie = await RozliczenieRoczneKpirSupport.RegulyAsync(reguly, @do.Year, ct).ConfigureAwait(false);
        return rozliczenie.IsFailure ? rozliczenie.Error : (wzorDo.Value, regula.Value, rozliczenie.Value.Regula);
    }

    /// <summary>Roczny: wszystkie miesiące zamknięte i bufor pusty (błąd). Na żądanie: otwarte miesiące i bufor to ostrzeżenia (plik może się jeszcze zmienić).</summary>
    private async Task<Result> SprawdzOkresyAsync(ZadanieJpk zadanie, int rok, List<OstrzezenieJpk> ostrzezenia, CancellationToken ct)
    {
        var statusy = (await okresy.ListAsync(rok, ct).ConfigureAwait(false)).ToDictionary(o => o.Miesiac, o => o.Status);
        var liczby = await wpisy.LiczbyAsync(rok, ct).ConfigureAwait(false);
        var miesiace = Enumerable.Range(zadanie.DataOd.Month, zadanie.DataDo.Month - zadanie.DataOd.Month + 1).ToList();
        var otwarte = miesiace.Where(m => statusy.GetValueOrDefault(m, StatusOkresuKpir.Otwarty) == StatusOkresuKpir.Otwarty).ToList();
        var zBuforem = miesiace.Where(m => liczby.GetValueOrDefault((m, StatusWpisuKpir.Roboczy)) > 0).ToList();
        string Lista(IEnumerable<int> m) => string.Join(", ", m.Select(x => x.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)));

        if (zadanie.CelZlozenia != CelZlozeniaJpk.NaZadanie)
        {
            if (otwarte.Count > 0)
            {
                return Error.BusinessRule("kpir.jpk_okres_otwarty", $"Roczny JPK_PKPIR wymaga zamkniętych wszystkich miesięcy — otwarte: {Lista(otwarte)}.").WithArgs(("miesiace", Lista(otwarte)));
            }

            if (zBuforem.Count > 0)
            {
                return Error.BusinessRule("kpir.jpk_bufor", $"W miesiącach {Lista(zBuforem)} są zapisy w buforze — zaksięguj je albo usuń.").WithArgs(("miesiace", Lista(zBuforem)));
            }

            return Result.Success();
        }

        if (otwarte.Count > 0)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.okres_otwarty", new Dictionary<string, object?> { ["miesiace"] = Lista(otwarte) }));
        }

        if (zBuforem.Count > 0)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.bufor", new Dictionary<string, object?> { ["miesiace"] = Lista(zBuforem) }));
        }

        return Result.Success();
    }

    /// <summary>Opcjonalne dane kontaktowe z profilu firmy; wartości niezgodne ze schematem są pomijane z ostrzeżeniem (nie blokują pliku).</summary>
    private static (string? Email, string? Telefon) Kontakt(string? email, string? telefon, List<OstrzezenieJpk> ostrzezenia)
    {
        var e = email?.Trim();
        var t = telefon?.Trim();
        var emailOk = !string.IsNullOrEmpty(e) && e.Length is >= 3 and <= 255 && e.IndexOf('@', StringComparison.Ordinal) is > 0 && e.IndexOf('@', StringComparison.Ordinal) < e.Length - 1;
        var telefonOk = !string.IsNullOrEmpty(t) && t.Length <= 16 && !t.Any(char.IsControl);
        if ((!string.IsNullOrEmpty(e) && !emailOk) || (!string.IsNullOrEmpty(t) && !telefonOk))
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.pominieto_kontakt"));
        }

        return (emailOk ? e : null, telefonOk ? t : null);
    }
}

/// <summary>Blokada miesięcy księgi po oznaczeniu pliku JPK_PKPIR jako wysłanego (ADR-031: blokada twarda — odblokowanie tylko przez właściciela z uzasadnieniem).</summary>
internal sealed class PkpirJpkBlokadaOkresu(IOkresKpirRepository okresy, TimeProvider time) : IJpkBlokadaOkresu
{
    public string Rodzaj => PkpirJpkGenerator.KodRodzaju;

    /// <summary>Roczny plik wymaga, by wszystkie miesiące roku były nadal zamknięte (nikt nie otworzył księgi po wygenerowaniu pliku).</summary>
    public async Task<Result> SprawdzAsync(PlikJpk plik, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plik);
        if (plik.CelZlozenia == CelZlozeniaJpk.NaZadanie)
        {
            return Result.Success();
        }

        var statusy = (await okresy.ListAsync(plik.Rok, cancellationToken).ConfigureAwait(false)).ToDictionary(o => o.Miesiac, o => o.Status);
        var otwarte = Miesiace(plik).Where(m => statusy.GetValueOrDefault(m, StatusOkresuKpir.Otwarty) == StatusOkresuKpir.Otwarty).ToList();
        return otwarte.Count == 0
            ? Result.Success()
            : Error.BusinessRule("kpir.jpk_okres_otwarty", $"Księga zmieniła się po wygenerowaniu pliku — otwarte miesiące: {string.Join(", ", otwarte.Select(m => m.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)))}. Wygeneruj plik ponownie po zamknięciu.")
                .WithArgs(("miesiace", string.Join(", ", otwarte.Select(m => m.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)))));
    }

    /// <summary>Zamknięte miesiące okresu pliku przechodzą w stan zablokowany; otwartych (plik „na żądanie” z niezamkniętej księgi) nie rusza.</summary>
    public async Task<Result> ZablokujAsync(PlikJpk plik, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plik);
        var istniejace = (await okresy.ListAsync(plik.Rok, cancellationToken).ConfigureAwait(false)).ToDictionary(o => o.Miesiac);
        foreach (var miesiac in Miesiace(plik))
        {
            if (istniejace.TryGetValue(miesiac, out var okres) && okres.Status == StatusOkresuKpir.Zamkniety)
            {
                var wynik = okres.Zablokuj(time.GetUtcNow());
                if (wynik.IsFailure)
                {
                    return wynik;
                }
            }
        }

        return Result.Success();
    }

    private static IEnumerable<int> Miesiace(PlikJpk plik) => Enumerable.Range(plik.DataOd.Month, plik.DataDo.Month - plik.DataOd.Month + 1);
}
