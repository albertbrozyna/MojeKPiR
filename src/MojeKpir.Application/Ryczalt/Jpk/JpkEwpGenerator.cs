using System.Globalization;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt.Jpk;

/// <summary>Generator JPK_EWP (4) w rejestrze <see cref="IJpkGenerator"/>: zaksięgowane zapisy ewidencji przychodów z okresu (ADR-105).</summary>
internal sealed class JpkEwpGenerator(
    IRuleSetResolver reguly, IFirmaRepository firmy, IEwidencjaPrzychodowRepository ewidencja, IStanPoczatkowyRepository stany, IKsefRepository ksef, MiesiaceJpkEwp miesiace, TimeProvider time)
    : IJpkGenerator
{
    public const string KodRodzaju = "EWP";

    public string Rodzaj => KodRodzaju;

    public string KodSchematu => "EWP/4";

    public async Task<Result<WynikGeneracjiJpk>> GenerujAsync(ZadanieJpk zadanie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zadanie);
        var regula = (await reguly.ForAsync(zadanie.DataDo, cancellationToken).ConfigureAwait(false)).Get(JpkEwpRuleKeys.Jpk);
        if (regula.IsFailure)
        {
            return regula.Error;
        }

        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (firma?.Nip is not { } nipTekst || Nip.Create(nipTekst) is not { IsSuccess: true } nip)
        {
            return Error.BusinessRule("ryczalt.jpk_brak_nip", "Profil firmy nie ma NIP — uzupełnij dane firmy przed wygenerowaniem JPK_EWP.");
        }

        var ostrzezenia = new List<OstrzezenieJpk>();
        var stan = await StanMiesiecyAsync(zadanie, ostrzezenia, cancellationToken).ConfigureAwait(false);
        if (stan.IsFailure)
        {
            return stan.Error;
        }

        var zapisy = await ewidencja.ZaksiegowaneAsync(zadanie.DataOd.Year, cancellationToken).ConfigureAwait(false);
        var okresu = zapisy.Where(w => w.DataPrzychodu >= zadanie.DataOd && w.DataPrzychodu <= zadanie.DataDo).ToList();
        var wiersze = WierszeEwp.Zbuduj(okresu, regula.Value, await NumeryKsefAsync(zapisy, okresu, cancellationToken).ConfigureAwait(false));
        if (wiersze.IsFailure)
        {
            return wiersze.Error;
        }

        if (wiersze.Value.Wiersze.Count == 0)
        {
            return Error.BusinessRule("ryczalt.jpk_pusta_ewidencja", "W tym okresie nie ma zaksięgowanych przychodów — schemat JPK_EWP wymaga co najmniej jednego wiersza.");
        }

        if (await stany.GetAsync(zadanie.DataOd.Year, cancellationToken).ConfigureAwait(false)
            is { Status: StatusStanuPoczatkowego.Zatwierdzony, Wartosci.PrzychodNarastajaco: not 0m })
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.ewp_stan_poczatkowy"));
        }

        var (email, telefon) = (KontaktJpk.Email(firma.Email), KontaktJpk.Telefon(firma.Telefon));
        if ((!string.IsNullOrWhiteSpace(firma.Email) && email is null) || (!string.IsNullOrWhiteSpace(firma.Telefon) && telefon is null))
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.pominieto_kontakt"));
        }

        return JpkEwpBudowniczy.Zbuduj(
            regula.Value, new NaglowekEwp(nip.Value.Value, email, telefon, zadanie.Podatnik, zadanie.CelZlozenia, zadanie.DataOd, zadanie.DataDo, time.GetUtcNow()), wiersze.Value.Wiersze) with
        {
            Ostrzezenia = [.. ostrzezenia, .. wiersze.Value.Ostrzezenia],
        };
    }

    /// <summary>Plik roczny wymaga zamkniętych miesięcy; przy pliku na żądanie otwarte miesiące i szkice to ostrzeżenia.</summary>
    private async Task<Result> StanMiesiecyAsync(ZadanieJpk zadanie, List<OstrzezenieJpk> ostrzezenia, CancellationToken ct)
    {
        var otwarte = await miesiace.OtwarteAsync(zadanie.DataOd, zadanie.DataDo, ct).ConfigureAwait(false);
        if (zadanie.CelZlozenia != CelZlozeniaJpk.NaZadanie)
        {
            return MiesiaceJpkEwp.Sprawdz(otwarte);
        }

        if (otwarte.Count > 0)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.ewp_miesiace_otwarte", Miesiace(otwarte)));
        }

        var szkice = new List<int>();
        for (var m = zadanie.DataOd.Month; m <= zadanie.DataDo.Month; m++)
        {
            if ((await ewidencja.RoboczeAsync(zadanie.DataOd.Year, m, ct).ConfigureAwait(false)).Any(w => w.DataPrzychodu >= zadanie.DataOd && w.DataPrzychodu <= zadanie.DataDo))
            {
                szkice.Add(m);
            }
        }

        if (szkice.Count > 0)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.ewp_szkice", Miesiace(szkice)));
        }

        return Result.Success();
    }

    private static Dictionary<string, object?> Miesiace(IEnumerable<int> miesiace) => new() { ["miesiace"] = MiesiaceJpkEwp.Lista(miesiace) };

    /// <summary>
    /// Numery nadane przez KSeF po zaksięgowaniu faktury (zapis ewidencji jest niezmienny, więc sam ich nie dostaje). Storno bierze numer zapisu, który odwraca.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, string>> NumeryKsefAsync(IReadOnlyList<WpisEwidencji> rok, IReadOnlyList<WpisEwidencji> okres, CancellationToken ct)
    {
        var wedlugId = rok.ToDictionary(w => w.Id.Value);
        var zrodla = okres.Where(w => w.NumerKsef is null)
            .Select(w => (Wpis: w, Zrodlo: w.PowiazanyWpisId is { } p ? wedlugId.GetValueOrDefault(p) : w))
            .Where(p => p.Zrodlo?.DokumentZrodlowyId is not null).ToList();
        if (zrodla.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var numery = zrodla.Select(p => p.Zrodlo!.NumerDowodu).Distinct(StringComparer.Ordinal).ToList();
        var nadane = (await ksef.AktywneAsync(SrodowiskoKsef.Produkcja, numery, ct).ConfigureAwait(false))
            .Where(w => w is { Status: StatusWysylkiKsef.Przyjeta, NumerKsef: not null })
            .GroupBy(w => w.FakturaId).ToDictionary(g => g.Key, g => g.First().NumerKsef!);
        return zrodla.Where(p => nadane.ContainsKey(p.Zrodlo!.DokumentZrodlowyId!.Value)).ToDictionary(p => p.Wpis.Id.Value, p => nadane[p.Zrodlo!.DokumentZrodlowyId!.Value]);
    }
}

/// <summary>Miesiące ryczałtu, które powinny być zamknięte przed rocznym JPK_EWP.</summary>
public sealed class MiesiaceJpkEwp(IEwidencjaPrzychodowRepository ewidencja, IFirmaRepository firmy)
{
    /// <summary>Otwarte miesiące okresu, w których firma była na ryczałcie i prowadziła już ewidencję.</summary>
    public async Task<IReadOnlyList<int>> OtwarteAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var zamkniete = (await ewidencja.OkresyAsync(od.Year, cancellationToken).ConfigureAwait(false)).Where(o => o.Zamkniety).Select(o => o.Miesiac).ToHashSet();
        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        return [.. Enumerable.Range(od.Month, @do.Month - od.Month + 1).Where(m =>
        {
            var koniec = new DateOnly(od.Year, m, DateTime.DaysInMonth(od.Year, m));
            return !zamkniete.Contains(m) && !(firma?.DataRozpoczeciaEwidencji > koniec)
                && firma?.NaDzien(RodzajUstawienia.FormaOpodatkowania, koniec)?.Wartosc == StawkiRyczaltu.Forma;
        })];
    }

    public static Result Sprawdz(IReadOnlyCollection<int> otwarte)
    {
        ArgumentNullException.ThrowIfNull(otwarte);
        return otwarte.Count == 0
            ? Result.Success()
            : Error.BusinessRule("ryczalt.jpk_okres_otwarty", $"Roczny JPK_EWP wymaga zamkniętych miesięcy ewidencji — otwarte: {Lista(otwarte)}.").WithArgs(("miesiace", Lista(otwarte)));
    }

    public static string Lista(IEnumerable<int> miesiace) => string.Join(", ", miesiace.Select(m => m.ToString("D2", CultureInfo.InvariantCulture)));
}

/// <summary>
/// Zatwierdzenie i oznaczenie wysłania rocznego pliku wymaga, by miesiące były nadal zamknięte. Osobnej blokady po wysłaniu nie ma: ponowne otwarcie miesiąca
/// i tak wymaga uprawnienia, uzasadnienia i jest audytowane, a potem składa się korektę.
/// </summary>
internal sealed class JpkEwpBlokadaOkresu(MiesiaceJpkEwp miesiace) : IJpkBlokadaOkresu
{
    public string Rodzaj => JpkEwpGenerator.KodRodzaju;

    public async Task<Result> SprawdzAsync(PlikJpk plik, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plik);
        return plik.CelZlozenia == CelZlozeniaJpk.NaZadanie
            ? Result.Success()
            : MiesiaceJpkEwp.Sprawdz(await miesiace.OtwarteAsync(plik.DataOd, plik.DataDo, cancellationToken).ConfigureAwait(false));
    }

    public Task<Result> ZablokujAsync(PlikJpk plik, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
}
