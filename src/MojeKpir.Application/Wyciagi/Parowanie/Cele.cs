using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Wyciagi.Parowanie;

/// <summary>
/// Z czym powiązać transakcję: <see cref="Cel"/> z rejestru, a dalej tylko pola tego celu. <see cref="ZapisId"/> wskazuje zapis, który już jest w programie
/// (nic nowego nie powstaje).
/// </summary>
public sealed record DopasowanieDane(
    string Cel, IReadOnlyList<AlokacjaDane>? Alokacje = null, bool Automatycznie = false, Guid? KontrahentId = null, string? KontrahentNazwa = null, decimal? Kurs = null, string? Okres = null,
    string? Rodzaj = null, Guid? ZapisId = null, string? Opis = null, decimal? Spoleczne = null, decimal? Zdrowotna = null, decimal? Fundusze = null);

/// <summary>Propozycja jednego celu z powodami; pewność liczy silnik z wag firmy.</summary>
public sealed record PropozycjaCelu(DopasowanieDane Dane, IReadOnlyList<UzasadnienieDopasowania> Uzasadnienia, IReadOnlyList<Rozrachunek> Rozrachunki);

public sealed record ZapisCelu(Guid? Id, bool Utworzony, string? Okres = null);

/// <summary>
/// Cel dopasowania (ADR-092): co powstaje z transakcji i jak to cofnąć. Kolejny rodzaj wpłaty, także z pluginu, to nowa klasa.
/// Wszystko dzieje się w transakcji bazy komendy parowania.
/// </summary>
public interface ICelDopasowania
{
    string Kod { get; }

    int Kolejnosc { get; }

    /// <summary>Uprawnienie wymagane obok <c>wyciagi.dopasuj</c>; bez niego cel jest niewidoczny.</summary>
    string? Uprawnienie { get; }

    /// <summary>Czy pewną propozycję wolno przyjąć bez człowieka (gdy firma to włączyła).</summary>
    bool Automatyczny => false;

    /// <summary>Domyślne początki rachunków i słowa, po których poznaje się taki przelew; <c>null</c> — cel ich nie używa.</summary>
    string? DomyslneRozpoznawanie => null;

    /// <summary>Powody inne niż reguły rozrachunków.</summary>
    IReadOnlyList<WagaDomyslna> Wagi => [];

    Task<IReadOnlyList<PropozycjaCelu>> ProponujAsync(KontekstParowania kontekst, CancellationToken cancellationToken);

    Task<Result<ZapisCelu>> ZapiszAsync(TransakcjaBankowa transakcja, DopasowanieDane dane, CancellationToken cancellationToken);

    /// <summary>Usuwa zapis utworzony z dopasowania; brak zapisu (usunięty już gdzie indziej) nie jest błędem.</summary>
    Task<Result> CofnijAsync(Guid zapisId, string powod, CancellationToken cancellationToken);
}

/// <summary>Płatność z wyciągu przypisana do rozrachunków.</summary>
internal sealed class RozrachunkiCel(
    IRozrachunkiRepository rozrachunki, IKontrahentRepository kontrahenci, PrzypisywaniePlatnosci przypisywanie, IEnumerable<IMatchingRule> reguly, IParowanieRepository parowanie,
    IRequestHandler<AnulujPlatnosc, Result<PlatnoscDto>> anulowanie, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time) : ICelDopasowania
{
    public const string KodCelu = "rozrachunki";
    private const string FormaPrzelew = "przelew";
    private const int MaksymalnieWGrupie = 50;

    private readonly IReadOnlyList<IMatchingRule> _reguly = [.. reguly];
    private IReadOnlyList<Rozrachunek>? _otwarte;

    public string Kod => KodCelu;

    public int Kolejnosc => 10;

    public string? Uprawnienie => "platnosci.edycja";

    public bool Automatyczny => true;

    public async Task<IReadOnlyList<PropozycjaCelu>> ProponujAsync(KontekstParowania kontekst, CancellationToken cancellationToken)
    {
        _otwarte ??= await rozrachunki.OtwarteAsync(null, cancellationToken).ConfigureAwait(false);
        var pasujace = _otwarte.Where(r => r.Waluta == kontekst.Transakcja.Waluta && r.Saldo != 0m && r.Splaca(kontekst.Kierunek) == r.Saldo > 0m).ToList();
        if (pasujace.Count > 0)
        {
            // Zapłata części tej samej wysokości jest już wpisana (np. z paczki przelewów) i czeka na transakcję: rozrachunek z resztą salda nie może przyjąć jej drugi raz.
            var (dni, data) = (kontekst.Ustawienia.TolerancjaDni, kontekst.Transakcja.DataKsiegowania);
            var zaplacone = (await parowanie.PlatnosciBezTransakcjiAsync(kontekst.Kierunek, kontekst.Transakcja.Waluta, kontekst.Kwota, data.AddDays(-dni), data.AddDays(dni), cancellationToken).ConfigureAwait(false))
                .SelectMany(p => p.Alokacje).Select(a => a.RozrachunekId).ToHashSet();
            pasujace.RemoveAll(r => zaplacone.Contains(r.Id));
        }

        var wynik = new List<PropozycjaCelu>();
        foreach (var kandydat in pasujace.Select(r => new KandydatDopasowania([r])).Concat(Grupy(kontekst, pasujace)))
        {
            var powody = _reguly.Select(r => r.Ocen(kontekst, kandydat)).OfType<UzasadnienieDopasowania>().ToList();
            if (powody.Count > 0)
            {
                wynik.Add(new PropozycjaCelu(new DopasowanieDane(Kod, Rozdziel(kontekst.Kwota, kandydat)), powody, kandydat.Rozrachunki));
            }
        }

        return wynik;
    }

    public async Task<Result<ZapisCelu>> ZapiszAsync(TransakcjaBankowa transakcja, DopasowanieDane dane, CancellationToken cancellationToken)
    {
        if (transakcja.DataKsiegowania > kalendarz.Today())
        {
            return Error.Validation("platnosc.nieprawidlowa", "Dane płatności są nieprawidłowe.", new Dictionary<string, string[]> { ["data"] = ["Dzień płatności nie może być w przyszłości."] });
        }

        var alokacje = dane.Alokacje ?? [];
        var pierwszy = alokacje.Count > 0 ? await rozrachunki.RozrachunekAsync(new RozrachunekId(alokacje[0].RozrachunekId), cancellationToken).ConfigureAwait(false) : null;
        var kontrahentId = dane.KontrahentId ?? (string.IsNullOrWhiteSpace(dane.KontrahentNazwa) ? pierwszy?.KontrahentId : null);
        var strona = await StronaPlatnosci.UstalAsync(kontrahenci, kontrahentId, dane.KontrahentNazwa ?? pierwszy?.KontrahentNazwa ?? transakcja.KontrahentNazwa, cancellationToken).ConfigureAwait(false);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var p = Platnosc.Zarejestruj(
            new PlatnoscId(ids.NewId()), transakcja.TenantId,
            new DanePlatnosci(
                transakcja.Kwota > 0m ? KierunekPlatnosci.Wplyw : KierunekPlatnosci.Wyplyw, transakcja.DataKsiegowania, Math.Abs(transakcja.Kwota), transakcja.Waluta, FormaPrzelew, kontrahentId,
                strona.Value.Nazwa, ReguliWyciagow.Przytnij(dane.Opis ?? transakcja.Tytul, Platnosc.MaksymalnaDlugoscOpisu), ZrodloPlatnosci.Wyciag, Kurs: dane.Kurs),
            time.GetUtcNow());
        if (p.IsFailure)
        {
            return p.Error;
        }

        if (alokacje.Count > 0 && await przypisywanie.WskazaneAsync(p.Value, alokacje, cancellationToken).ConfigureAwait(false) is { IsFailure: true } blad)
        {
            return blad.Error;
        }

        if (dane.Automatycznie)
        {
            await przypisywanie.NajstarszeAsync(p.Value, cancellationToken).ConfigureAwait(false);
        }

        rozrachunki.Add(p.Value);
        return new ZapisCelu(p.Value.Id.Value, Utworzony: true);
    }

    public async Task<Result> CofnijAsync(Guid zapisId, string powod, CancellationToken cancellationToken)
    {
        var wynik = await anulowanie.Handle(new AnulujPlatnosc(zapisId, powod), cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure && wynik.Error.Code is not ("platnosc.anulowana" or "platnosc.nie_istnieje") ? wynik.Error : Result.Success();
    }

    /// <summary>Jeden przelew za kilka dokumentów: wszystkie wymienione w tytule albo wszystkie otwarte dokumenty znanego nadawcy, gdy ich suma zgadza się co do grosza.</summary>
    private static IEnumerable<KandydatDopasowania> Grupy(KontekstParowania kontekst, List<Rozrachunek> pasujace)
    {
        var wTytule = pasujace.Where(r => kontekst.MaNumer(r.Numer) || (r.DokumentId is { } d && kontekst.DokumentyKsef.Contains(d))).Take(MaksymalnieWGrupie).ToList();
        if (wTytule.Count > 1)
        {
            yield return new KandydatDopasowania(wTytule);
        }

        var nadawcy = pasujace.Where(r => r.KontrahentId is { } k && (kontekst.KontrahenciRachunku.Contains(k) || (r.KontrahentNip is { } nip && kontekst.Nipy.Contains(TekstParowania.Cyfry(nip)))));
        foreach (var g in nadawcy.GroupBy(r => r.KontrahentId))
        {
            var lista = g.ToList();
            if (lista.Count is > 1 and <= MaksymalnieWGrupie && lista.Sum(r => Math.Abs(r.Saldo)) == kontekst.Kwota && !lista.ToHashSet().SetEquals(wTytule))
            {
                yield return new KandydatDopasowania(lista);
            }
        }
    }

    private static List<AlokacjaDane> Rozdziel(decimal kwota, KandydatDopasowania kandydat)
    {
        var wynik = new List<AlokacjaDane>();
        foreach (var r in kandydat.Rozrachunki)
        {
            var czesc = Math.Min(kwota, Math.Abs(r.Saldo));
            if (czesc > 0m)
            {
                wynik.Add(new AlokacjaDane(r.Id.Value, czesc));
                kwota -= czesc;
            }
        }

        return wynik;
    }
}

/// <summary>Płatność wpisana wcześniej ręcznie albo z faktury zaliczkowej — powiązanie zapobiega policzeniu tych samych pieniędzy dwa razy.</summary>
internal sealed class IstniejacaPlatnoscCel(IRozrachunkiRepository rozrachunki, IParowanieRepository parowanie) : ICelDopasowania
{
    public string Kod => "platnosc";

    public int Kolejnosc => 20;

    public string? Uprawnienie => "platnosci.edycja";

    public IReadOnlyList<WagaDomyslna> Wagi => [new(PowodyParowania.IstniejacyZapis, 0.7m)];

    public async Task<IReadOnlyList<PropozycjaCelu>> ProponujAsync(KontekstParowania kontekst, CancellationToken cancellationToken)
    {
        var dni = kontekst.Ustawienia.TolerancjaDni;
        var data = kontekst.Transakcja.DataKsiegowania;
        var platnosci = await parowanie.PlatnosciBezTransakcjiAsync(kontekst.Kierunek, kontekst.Transakcja.Waluta, kontekst.Kwota, data.AddDays(-dni), data.AddDays(dni), cancellationToken).ConfigureAwait(false);
        return
        [
            .. platnosci.Select(p => new PropozycjaCelu(
                new DopasowanieDane(Kod, ZapisId: p.Id.Value),
                [new(PowodyParowania.IstniejacyZapis, 1m, WplatyPubliczne.Data(p.Data)), new(PowodyParowania.KwotaDokladna, 1m)], [])),
        ];
    }

    public async Task<Result<ZapisCelu>> ZapiszAsync(TransakcjaBankowa transakcja, DopasowanieDane dane, CancellationToken cancellationToken)
    {
        if (dane.ZapisId is not { } id || await rozrachunki.PlatnoscAsync(new PlatnoscId(id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return RozrachunkiSupport.PlatnoscNieIstnieje;
        }

        return p.Anulowana || p.KompensataId is not null || p.Waluta != transakcja.Waluta || p.Kwota != Math.Abs(transakcja.Kwota) || p.Kierunek != (transakcja.Kwota > 0m ? KierunekPlatnosci.Wplyw : KierunekPlatnosci.Wyplyw)
            ? BledyCelu.InnyZapis
            : new ZapisCelu(id, Utworzony: false);
    }

    public Task<Result> CofnijAsync(Guid zapisId, string powod, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
}

/// <summary>Składki ZUS — wpłatę zapisuje i usuwa istniejąca komenda modułu ZUS.</summary>
internal sealed class ZusCel(
    IZusRepository zus, IParowanieRepository parowanie, IRequestHandler<ZarejestrujPlatnoscZus, Result<PlatnoscZusDto>> zapis, IRequestHandler<UsunPlatnoscZus, Result> usuniecie,
    IValidator<ZarejestrujPlatnoscZus> walidator) : ICelDopasowania
{
    // Numer rachunku składkowego: 2 cyfry kontrolne, 60000002026, 3 cyfry, NIP (zus.pl/eskladka, sprawdzone 2026-12-23).
    private const string PoczatekRachunku = "60000002026";

    public string Kod => "zus";

    public int Kolejnosc => 30;

    public string? Uprawnienie => "zus.edycja";

    public string? DomyslneRozpoznawanie => PoczatekRachunku;

    public IReadOnlyList<WagaDomyslna> Wagi => [new(PowodyParowania.RozpoznanyPrzelew, 0.8m), new(PowodyParowania.IstniejacyZapis, 0.7m)];

    public async Task<IReadOnlyList<PropozycjaCelu>> ProponujAsync(KontekstParowania kontekst, CancellationToken cancellationToken)
    {
        if (!WplatyPubliczne.Rozpoznany(kontekst, this))
        {
            return [];
        }

        var data = kontekst.Transakcja.DataKsiegowania;
        var wplaty = await zus.PlatnosciAsync(cancellationToken).ConfigureAwait(false);
        var powody = new List<UzasadnienieDopasowania> { new(PowodyParowania.RozpoznanyPrzelew, 1m, kontekst.Transakcja.KontrahentIbanMaskowany) };
        var istniejace = await WplatyPubliczne.WolnyAsync(
            parowanie, kontekst, wplaty.Select(p => (p.Id.Value, p.Data, p.Kwota)), cancellationToken).ConfigureAwait(false);
        if (istniejace is { } id)
        {
            var p = wplaty.First(x => x.Id.Value == id);
            return [new PropozycjaCelu(new DopasowanieDane(Kod, Okres: Miesiac(p.Miesiac), ZapisId: id), [.. powody, new(PowodyParowania.IstniejacyZapis, 1m, WplatyPubliczne.Data(p.Data))], [])];
        }

        // Zatwierdzone składki bez wpłaty na tę samą kwotę wskazują miesiąc; inaczej poprzedni miesiąc, bo składki płaci się za miniony.
        var nalezne = (await zus.SkladkiAsync(cancellationToken).ConfigureAwait(false)).GroupBy(s => s.Miesiac).Select(g => g.MaxBy(s => s.Wersja)!)
            .Where(s => s.Razem == kontekst.Kwota && s.Miesiac <= data && !wplaty.Any(p => p.Miesiac == s.Miesiac && p.Rodzaj == RodzajPlatnosciZus.Skladki)).MaxBy(s => s.Miesiac);
        if (nalezne is not null)
        {
            powody.Add(new UzasadnienieDopasowania(PowodyParowania.KwotaDokladna, 1m));
        }

        return [new PropozycjaCelu(new DopasowanieDane(Kod, Okres: Miesiac(nalezne?.Miesiac ?? data.AddMonths(-1))), powody, [])];
    }

    public async Task<Result<ZapisCelu>> ZapiszAsync(TransakcjaBankowa transakcja, DopasowanieDane dane, CancellationToken cancellationToken)
    {
        if (WplatyPubliczne.Blad(transakcja) is { } blad)
        {
            return blad;
        }

        if (dane.ZapisId is { } id)
        {
            return (await zus.PlatnosciAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(p => p.Id.Value == id) is { } p && p.Kwota == -transakcja.Kwota
                ? new ZapisCelu(id, Utworzony: false, Miesiac(p.Miesiac))
                : BledyCelu.InnyZapis;
        }

        var komenda = new ZarejestrujPlatnoscZus(new PlatnoscZusDane(
            transakcja.DataKsiegowania, dane.Okres ?? string.Empty, -transakcja.Kwota, dane.Rodzaj, dane.Spoleczne, dane.Zdrowotna, dane.Fundusze,
            Opis: ReguliWyciagow.Przytnij(dane.Opis ?? transakcja.Tytul, PlatnoscZus.MaksymalnaDlugoscOpisu)));
        if (WplatyPubliczne.Bledy(await walidator.ValidateAsync(komenda, cancellationToken).ConfigureAwait(false)) is { } niepoprawne)
        {
            return niepoprawne;
        }

        var wynik = await zapis.Handle(komenda, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : new ZapisCelu(wynik.Value.Id, Utworzony: true, dane.Okres);
    }

    public async Task<Result> CofnijAsync(Guid zapisId, string powod, CancellationToken cancellationToken) =>
        WplatyPubliczne.BrakToNieBlad(await usuniecie.Handle(new UsunPlatnoscZus(zapisId), cancellationToken).ConfigureAwait(false));

    private static string Miesiac(DateOnly d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}

/// <summary>Zaliczka na podatek dochodowy — wpłatę zapisuje i usuwa istniejąca komenda modułu PIT.</summary>
internal sealed class PitCel(
    IPitRepository pit, IFirmaRepository firmy, IParowanieRepository parowanie, IRequestHandler<ZarejestrujWplatePit, Result<WplataPitDto>> zapis, IRequestHandler<UsunWplatePit, Result> usuniecie,
    IValidator<ZarejestrujWplatePit> walidator) : ICelDopasowania
{
    public string Kod => "pit";

    public int Kolejnosc => 40;

    public string? Uprawnienie => "pit.edycja";

    public string? DomyslneRozpoznawanie => PrzelewPodatkowy.PoczatekMikrorachunku;

    public IReadOnlyList<WagaDomyslna> Wagi => PrzelewPodatkowy.Wagi;

    public async Task<IReadOnlyList<PropozycjaCelu>> ProponujAsync(KontekstParowania kontekst, CancellationToken cancellationToken)
    {
        var tytul = PrzelewPodatkowy.Z(kontekst.Tytul);
        if (!WplatyPubliczne.Rozpoznany(kontekst, this) || tytul.Pasuje("PIT", "PPL", "PPE", "PPD") is not { } sila)
        {
            return [];
        }

        var data = kontekst.Transakcja.DataKsiegowania;
        var wplaty = await pit.WplatyAsync(cancellationToken).ConfigureAwait(false);
        var powody = new List<UzasadnienieDopasowania> { new(PowodyParowania.RozpoznanyPrzelew, sila, tytul.Symbol ?? kontekst.Transakcja.KontrahentIbanMaskowany) };
        var istniejace = await WplatyPubliczne.WolnyAsync(parowanie, kontekst, wplaty.Select(w => (w.Id.Value, w.Data, w.Kwota)), cancellationToken).ConfigureAwait(false);
        if (istniejace is { } id)
        {
            var w = wplaty.First(x => x.Id.Value == id);
            return [new PropozycjaCelu(new DopasowanieDane(Kod, Okres: w.Okres, ZapisId: id), [.. powody, new(PowodyParowania.IstniejacyZapis, 1m, WplatyPubliczne.Data(w.Data))], [])];
        }

        var zaliczki = (await pit.ZaliczkiAsync(data.Year, cancellationToken).ConfigureAwait(false)).Concat(await pit.ZaliczkiAsync(data.Year - 1, cancellationToken).ConfigureAwait(false))
            .GroupBy(z => z.Okres).Select(g => g.MaxBy(z => z.Wersja)!).ToList();
        var okres = tytul.Okres;
        if (okres is not null)
        {
            powody.Add(new UzasadnienieDopasowania(PowodyParowania.OkresWTytule, 1m, okres));
        }

        var nalezna = zaliczki.Where(z => z.Zaliczka == kontekst.Kwota && (okres is null || z.Okres == okres) && !wplaty.Any(w => w.Okres == z.Okres)).MaxBy(z => z.Okres, StringComparer.Ordinal);
        if (nalezna is not null)
        {
            powody.Add(new UzasadnienieDopasowania(PowodyParowania.KwotaDokladna, 1m));
        }

        okres ??= nalezna?.Okres ?? PrzelewPodatkowy.PoprzedniOkres(data, await KwartalneAsync(data, cancellationToken).ConfigureAwait(false));
        return [new PropozycjaCelu(new DopasowanieDane(Kod, Okres: okres), powody, [])];
    }

    public async Task<Result<ZapisCelu>> ZapiszAsync(TransakcjaBankowa transakcja, DopasowanieDane dane, CancellationToken cancellationToken)
    {
        if (WplatyPubliczne.Blad(transakcja) is { } blad)
        {
            return blad;
        }

        if (dane.ZapisId is { } id)
        {
            return (await pit.WplatyAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(w => w.Id.Value == id) is { } w && w.Kwota == -transakcja.Kwota
                ? new ZapisCelu(id, Utworzony: false, w.Okres)
                : BledyCelu.InnyZapis;
        }

        var komenda = new ZarejestrujWplatePit(new WplataPitDane(
            transakcja.DataKsiegowania, dane.Okres ?? string.Empty, -transakcja.Kwota, ReguliWyciagow.Przytnij(dane.Opis ?? transakcja.Tytul, Domain.Pit.WplataPit.MaksymalnaDlugoscOpisu)));
        if (WplatyPubliczne.Bledy(await walidator.ValidateAsync(komenda, cancellationToken).ConfigureAwait(false)) is { } niepoprawne)
        {
            return niepoprawne;
        }

        var wynik = await zapis.Handle(komenda, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : new ZapisCelu(wynik.Value.Id, Utworzony: true, wynik.Value.Okres);
    }

    public async Task<Result> CofnijAsync(Guid zapisId, string powod, CancellationToken cancellationToken) =>
        WplatyPubliczne.BrakToNieBlad(await usuniecie.Handle(new UsunWplatePit(zapisId), cancellationToken).ConfigureAwait(false));

    private async Task<bool> KwartalneAsync(DateOnly data, CancellationToken ct) =>
        (await firmy.GetAsync(ct).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.OkresZaliczekPit, data)?.Wartosc == "Kwartalny";
}

/// <summary>Wpłata VAT. Program nie ma ewidencji wpłat VAT, więc dopasowanie tylko opisuje transakcję: czego i jakiego okresu dotyczy.</summary>
internal sealed class VatCel(IFirmaRepository firmy) : ICelDopasowania
{
    public string Kod => "vat";

    public int Kolejnosc => 50;

    public string? Uprawnienie => null;

    public string? DomyslneRozpoznawanie => PrzelewPodatkowy.PoczatekMikrorachunku;

    public IReadOnlyList<WagaDomyslna> Wagi => PrzelewPodatkowy.Wagi;

    public async Task<IReadOnlyList<PropozycjaCelu>> ProponujAsync(KontekstParowania kontekst, CancellationToken cancellationToken)
    {
        var tytul = PrzelewPodatkowy.Z(kontekst.Tytul);
        if (!WplatyPubliczne.Rozpoznany(kontekst, this) || tytul.Pasuje("VAT", "JPK") is not { } sila)
        {
            return [];
        }

        var data = kontekst.Transakcja.DataKsiegowania;
        var powody = new List<UzasadnienieDopasowania> { new(PowodyParowania.RozpoznanyPrzelew, sila, tytul.Symbol ?? kontekst.Transakcja.KontrahentIbanMaskowany) };
        if (tytul.Okres is { } zTytulu)
        {
            powody.Add(new UzasadnienieDopasowania(PowodyParowania.OkresWTytule, 1m, zTytulu));
        }

        var kwartalny = (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.OkresVat, data)?.Wartosc == "Kwartalny";
        return [new PropozycjaCelu(new DopasowanieDane(Kod, Okres: tytul.Okres ?? PrzelewPodatkowy.PoprzedniOkres(data, kwartalny)), powody, [])];
    }

    public Task<Result<ZapisCelu>> ZapiszAsync(TransakcjaBankowa transakcja, DopasowanieDane dane, CancellationToken cancellationToken)
    {
        if (transakcja.Waluta != Faktura.WalutaKrajowa)
        {
            return Task.FromResult<Result<ZapisCelu>>(BledyCelu.TylkoWydatekWZlotych);
        }

        return Task.FromResult<Result<ZapisCelu>>(LiczeniePit.Parsuj(dane.Okres) is null
            ? Error.Validation("wyciagi.okres", "Podaj okres, którego dotyczy wpłata.", new Dictionary<string, string[]> { ["okres"] = ["Okres w postaci RRRR-MM albo RRRR-Qn."] })
            : new ZapisCelu(null, Utworzony: false, dane.Okres));
    }

    public Task<Result> CofnijAsync(Guid zapisId, string powod, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
}

internal static class BledyCelu
{
    public static readonly Error InnyZapis = Error.BusinessRule("wyciagi.inny_zapis", "Wskazany zapis nie zgadza się z transakcją: ma inną kwotę, walutę albo kierunek.");
    public static readonly Error TylkoWydatekWZlotych = Error.BusinessRule("wyciagi.tylko_wydatek", "Wpłatą do ZUS albo na podatek może być tylko obciążenie rachunku w złotych.");
}

internal static class WplatyPubliczne
{
    public static string Data(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Wzorzec z samych cyfr to początek rachunku odbiorcy po cyfrach kontrolnych; pozostałe to słowa szukane w tytule i nazwie odbiorcy.</summary>
    public static bool Rozpoznany(KontekstParowania k, ICelDopasowania cel)
    {
        if (k.Transakcja.Kwota >= 0m || k.Transakcja.Waluta != Faktura.WalutaKrajowa)
        {
            return false;
        }

        var rachunek = k.Iban is { Length: 28 } iban && iban.StartsWith("PL", StringComparison.Ordinal) ? iban[4..] : string.Empty;
        return k.Ustawienia.Rozpoznawanie.GetValueOrDefault(cel.Kod, cel.DomyslneRozpoznawanie ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(w => w.All(c => char.IsAsciiDigit(c) || c == ' ')
                ? rachunek.StartsWith(TekstParowania.Cyfry(w), StringComparison.Ordinal)
                : k.Tytul.Contains(w, StringComparison.OrdinalIgnoreCase) || k.Transakcja.KontrahentNazwa?.Contains(w, StringComparison.OrdinalIgnoreCase) == true);
    }

    public static Error? Blad(TransakcjaBankowa t) => t.Kwota >= 0m || t.Waluta != Faktura.WalutaKrajowa ? BledyCelu.TylkoWydatekWZlotych : null;

    public static Error? Bledy(FluentValidation.Results.ValidationResult wynik) =>
        wynik.IsValid
            ? null
            : Error.Validation(
                "wyciagi.dopasowanie_niepoprawne", "Dane dopasowania są nieprawidłowe.",
                wynik.Errors.GroupBy(e => e.PropertyName is "miesiac" ? "okres" : e.PropertyName).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()));

    public static Result BrakToNieBlad(Result wynik) => wynik is { IsFailure: true, Error.Type: ErrorType.NotFound } ? Result.Success() : wynik;

    /// <summary>Wpłata wpisana wcześniej: ta sama kwota, dzień w granicach tolerancji i jeszcze bez transakcji.</summary>
    public static async Task<Guid?> WolnyAsync(IParowanieRepository parowanie, KontekstParowania k, IEnumerable<(Guid Id, DateOnly Data, decimal Kwota)> wplaty, CancellationToken ct)
    {
        var dzien = k.Transakcja.DataKsiegowania.DayNumber;
        var pasujace = wplaty.Where(w => w.Kwota == k.Kwota && Math.Abs(w.Data.DayNumber - dzien) <= k.Ustawienia.TolerancjaDni).OrderBy(w => Math.Abs(w.Data.DayNumber - dzien)).Select(w => w.Id).ToList();
        var zajete = await parowanie.PowiazaneZapisyAsync(pasujace, ct).ConfigureAwait(false);
        return pasujace.Where(id => !zajete.Contains(id)).Select(id => (Guid?)id).FirstOrDefault();
    }
}

/// <summary>
/// Tytuł przelewu podatkowego: <c>/TI/N1234567890/OKR/26M11/SFP/PIT5L</c> — identyfikator, okres (rok, rodzaj, numer) i symbol formularza. Bank może zapisać go inaczej, wtedy zostają słowa.
/// </summary>
public sealed partial record PrzelewPodatkowy(string Tytul, string? Okres, string? Symbol)
{
    // Mikrorachunek podatkowy: 2 cyfry kontrolne, 10100071222, 1 (PESEL) albo 2 (NIP), identyfikator (podatki.gov.pl, sprawdzone 2026-12-23).
    public const string PoczatekMikrorachunku = "10100071222";

    public static readonly IReadOnlyList<WagaDomyslna> Wagi =
        [new(PowodyParowania.RozpoznanyPrzelew, 0.8m), new(PowodyParowania.OkresWTytule, 0.3m), new(PowodyParowania.IstniejacyZapis, 0.7m)];

    public static PrzelewPodatkowy Z(string tytul)
    {
        var symbol = SymbolFormularza().Match(tytul) is { Success: true } s ? s.Groups[1].Value : null;
        string? okres = null;
        if (OkresPrzelewu().Match(tytul) is { Success: true } m)
        {
            var (rok, numer) = ("20" + m.Groups[1].Value, m.Groups[3].Value);
            okres = m.Groups[2].Value switch
            {
                "M" when numer.Length == 2 => $"{rok}-{numer}",
                "K" when numer.Length == 2 => $"{rok}-Q{numer[1]}",
                "R" => rok,
                _ => null,
            };
        }

        return new PrzelewPodatkowy(tytul, LiczeniePit.Parsuj(okres) is null ? null : okres, symbol);
    }

    /// <summary>1 — formularz podatku jest w tytule, 0,5 — tytuł nic nie mówi, <c>null</c> — to inny podatek.</summary>
    public decimal? Pasuje(params string[] symbole)
    {
        if (Symbol is not null)
        {
            return symbole.Any(s => Symbol.StartsWith(s, StringComparison.Ordinal)) ? 1m : null;
        }

        return Podatek().Matches(Tytul).Select(m => m.Value).ToList() is { Count: > 0 } slowa ? slowa.Any(symbole.Contains) ? 1m : null : 0.5m;
    }

    public static string PoprzedniOkres(DateOnly dzien, bool kwartalny)
    {
        var p = dzien.AddMonths(kwartalny ? -3 : -1);
        return kwartalny ? $"{p.Year}-Q{((p.Month - 1) / 3) + 1}" : p.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"/SFP/\s*([A-Z0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex SymbolFormularza();

    [GeneratedRegex(@"/OKR/\s*(\d{2})([A-Z])(\d*)", RegexOptions.CultureInvariant)]
    private static partial Regex OkresPrzelewu();

    [GeneratedRegex(@"(?<![A-Z])(?:PIT|PPL|PPE|PPD|VAT|JPK|CIT|PCC)(?![A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex Podatek();
}
