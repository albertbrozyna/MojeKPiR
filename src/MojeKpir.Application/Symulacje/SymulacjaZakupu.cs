using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Pojazdy;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;
using MojeKpir.Domain.Symulacje;

namespace MojeKpir.Application.Symulacje;

/// <summary>Reguła <c>leasing.zasady</c>: umowa krótsza niż ten procent normatywnego okresu amortyzacji nie daje kosztów z opłat.</summary>
public sealed record ZasadyLeasingu(decimal MinProcentOkresuAmortyzacji, string Jednostka);

/// <summary>
/// Założenia zakupu. Puste <see cref="Przychod"/> i <see cref="Koszty"/> (roczne, bez zakupu) bierze się z księgi, pustą formę i prawo do odliczenia VAT — z ustawień firmy.
/// Kredyt i leasing liczy się tylko po podaniu liczby rat.
/// </summary>
public sealed record ZalozeniaZakupu(
    DateOnly Data, decimal CenaNetto, string? SymbolKst, decimal StawkaVat = 23m, bool? OdliczamVat = null, decimal? StawkaAmortyzacji = null, bool Uzywany = false, string? RodzajPojazdu = null,
    string? Naped = null, int? EmisjaCo2 = null, bool WylacznieWFirmie = false, int Lata = 5, string? Forma = null, decimal? Przychod = null, decimal? Koszty = null, int? KredytRaty = null,
    decimal? KredytOprocentowanie = null, decimal? KredytWkladWlasny = null, decimal? KredytProwizja = null, int? LeasingRaty = null, decimal? LeasingOprocentowanie = null,
    decimal? LeasingWplata = null, decimal? LeasingWykup = null);

public sealed record RokZakupuDto(int Rok, decimal Zaplata, decimal VatOdliczony, decimal Koszt, decimal MniejPodatku, decimal MniejZdrowotnej, bool Strata);

/// <summary>Wariant finansowania i amortyzacji. <paramref name="KosztPoPodatkach"/> = zapłata − VAT − niższy podatek − niższa składka zdrowotna w całym horyzoncie.</summary>
public sealed record WariantZakupuDto(
    string Finansowanie, string FinansowanieNazwa, string? Metoda, string? MetodaNazwa, decimal Zaplata, decimal VatOdliczony, decimal Koszt, decimal MniejPodatku, decimal MniejZdrowotnej,
    decimal KosztPoPodatkach, decimal KosztPozniej, IReadOnlyList<RokZakupuDto> Lata, IReadOnlyList<string> Uwagi);

public sealed record PominietyWariantDto(string Finansowanie, string? Metoda, string Powod);

/// <summary>Warianty od najtańszego po podatkach; teksty są gotowe do pokazania.</summary>
public sealed record SymulacjaZakupuDto(
    DateOnly Data, int Lata, string Forma, string FormaNazwa, decimal Przychod, decimal Koszty, decimal CenaBrutto, decimal StawkaAmortyzacji, IReadOnlyList<WariantZakupuDto> Warianty,
    IReadOnlyList<PominietyWariantDto> Pominiete, IReadOnlyList<string> Ostrzezenia, IReadOnlyList<string> Zalozenia, string Zastrzezenie);

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record SymulujZakup(ZalozeniaZakupu Zalozenia) : IQuery<SymulacjaZakupuDto>, ITenantScoped;

public sealed class SymulujZakupValidator : AbstractValidator<SymulujZakup>
{
    public const int MaksymalnyHoryzont = 10;

    public SymulujZakupValidator(IEnumerable<IFormaSymulacjiPit> formy)
    {
        Pole("cenaNetto", z => Kwota(z.CenaNetto) && z.CenaNetto > 0m, "symzakup.blad.cena");
        Pole("data", z => z.Data.Year is >= 2000 and <= 2200, "symzakup.blad.data");
        Pole("symbolKst", z => !string.IsNullOrWhiteSpace(z.SymbolKst), "symzakup.blad.kst");
        Pole("stawkaVat", z => Procent(z.StawkaVat), "symzakup.blad.procent");
        Pole("lata", z => z.Lata is >= 1 and <= MaksymalnyHoryzont, "symzakup.blad.lata");
        Pole("emisjaCo2", z => z.EmisjaCo2 is null or (>= 0 and <= 2000), "symzakup.blad.emisja");
        Pole("forma", z => string.IsNullOrWhiteSpace(z.Forma) || formy.Any(f => f.Forma == z.Forma), "symzakup.blad.forma");
        Pole("przychod", z => z.Przychod is null || Kwota(z.Przychod.Value), "symzakup.blad.kwota");
        Pole("koszty", z => z.Koszty is null || Kwota(z.Koszty.Value), "symzakup.blad.kwota");
        Pole("kredytRaty", z => Raty(z.KredytRaty, z), "symzakup.blad.raty");
        Pole("leasingRaty", z => Raty(z.LeasingRaty, z), "symzakup.blad.raty");
        Pole("kredytOprocentowanie", z => z.KredytRaty is null || (z.KredytOprocentowanie is { } p && Procent(p)), "symzakup.blad.procent");
        Pole("leasingOprocentowanie", z => z.LeasingRaty is null || (z.LeasingOprocentowanie is { } p && Procent(p)), "symzakup.blad.procent");
        Pole("kredytWkladWlasny", z => Kwota(z.KredytWkladWlasny ?? 0m) && (z.KredytWkladWlasny ?? 0m) < z.CenaNetto * (1m + (z.StawkaVat / 100m)), "symzakup.blad.wklad");
        Pole("kredytProwizja", z => Kwota(z.KredytProwizja ?? 0m), "symzakup.blad.kwota");
        Pole("leasingWplata", z => Procent(z.LeasingWplata ?? 0m), "symzakup.blad.procent");
        Pole("leasingWykup", z => Procent(z.LeasingWykup ?? 0m) && (z.LeasingWplata ?? 0m) + (z.LeasingWykup ?? 0m) < 100m, "symzakup.blad.wykup");
    }

    /// <summary>Wszystkie raty muszą zmieścić się w horyzoncie, inaczej porównanie pomijałoby część zapłaty.</summary>
    private static bool Raty(int? raty, ZalozeniaZakupu z) => raty is null || (raty >= 1 && raty <= (z.Lata * 12) - z.Data.Month);

    private static bool Procent(decimal p) => p is >= 0m and <= 100m && decimal.Round(p, 2) == p;

    private static bool Kwota(decimal k) => k >= 0m && k <= WplataPit.MaksymalnaKwota && decimal.Round(k, 2) == k;

    private void Pole(string nazwa, Func<ZalozeniaZakupu, bool> warunek, string kod) =>
        RuleFor(x => x.Zalozenia).Must(warunek).OverridePropertyName(nazwa).WithErrorCode(kod).WithMessage(kod);
}

internal sealed class SymulujZakupHandler(
    SymulatorPit pit, VatKontekst vat, RegulyPojazdowDostep pojazdy, IRuleSetResolver reguly, IKlasyfikacjaKst kst, ISrodekTrwalyRepository srodki, IEnumerable<ISposobFinansowania> finansowania,
    IEnumerable<IFormaSymulacjiPit> formy, ICurrentPermissions uprawnienia, IIdGenerator ids, TimeProvider czas, ITranslator translator) : IRequestHandler<SymulujZakup, Result<SymulacjaZakupuDto>>
{
    private static readonly string[] Zalozenia = ["stale_dane", "pieniadz_w_czasie", "od_razu_w_uzyciu", "bez_kosztow_uzywania", "straty"];

    private const string Uzywany = "uzywany_lub_ulepszony";
    private const string Nowy = "fabrycznie_nowy";

    private sealed record Amortyzacja(string Metoda, string Nazwa, IReadOnlyList<PozycjaPlanuAmortyzacji> Plan, IReadOnlyList<string> Oswiadczenia);

    public async Task<Result<SymulacjaZakupuDto>> Handle(SymulujZakup request, CancellationToken cancellationToken)
    {
        var z = request.Zalozenia;
        var symbol = z.SymbolKst!.Trim();
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Blad(string pole, string klucz) => bledy.TryAdd(pole, [translator.T(klucz)]);

        var firma = await vat.FirmaAsync(cancellationToken).ConfigureAwait(false);
        var kodFormy = string.IsNullOrWhiteSpace(z.Forma) ? firma?.NaDzien(RodzajUstawienia.FormaOpodatkowania, z.Data)?.Wartosc : z.Forma;
        if (formy.FirstOrDefault(f => f.Forma == kodFormy) is not { } forma)
        {
            Blad("forma", "symzakup.blad.forma");
            forma = null!;
        }

        var odlicza = z.OdliczamVat ?? await vat.CzynnyAsync(z.Data, cancellationToken).ConfigureAwait(false);
        if (odlicza is null)
        {
            Blad("odliczamVat", "symzakup.blad.status_vat");
        }

        if (!kst.Istnieje(symbol))
        {
            Blad("symbolKst", "symzakup.blad.kst");
        }

        var slowniki = await SrodkiTrwaleSupport.SlownikiAsync(reguly, z.Data, cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        var ostrzezenia = new List<string>();
        var stawka = StawkaWykazu(slowniki.Value.Wykaz, symbol, z.StawkaAmortyzacji, ostrzezenia);
        if (stawka is null)
        {
            Blad("stawkaAmortyzacji", "symzakup.blad.stawka_amortyzacji");
        }

        var auto = await PojazdAsync(z, symbol, ostrzezenia, Blad, cancellationToken).ConfigureAwait(false);
        if (auto.IsFailure)
        {
            return auto.Error;
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("symzakup.niepoprawny", "Założenia zakupu są niepoprawne.", bledy);
        }

        var podstawa = await pit.PrzygotujAsync(new ZalozeniaSymulacjiPit(z.Data.Year, z.Przychod, z.Koszty), cancellationToken).ConfigureAwait(false);
        if (podstawa.IsFailure)
        {
            return podstawa.Error;
        }

        ostrzezenia.AddRange(podstawa.Value.Ostrzezenia.Select(o => translator.T(o)));
        if (podstawa.Value.Prognoza)
        {
            ostrzezenia.Add(translator.T("symzakup.uwaga.prognoza", podstawa.Value.MiesiaceKsiegi));
        }

        if (forma.OdPrzychodu)
        {
            ostrzezenia.Add(translator.T("symzakup.uwaga.ryczalt"));
        }

        var przedmiot = new PrzedmiotZakupu(z.Data, z.CenaNetto, z.StawkaVat, odlicza == true ? auto.Value.ProcentVat : 0m, auto.Value.Limit);
        var warunki = new WarunkiFinansowania(
            z.KredytRaty is { } kr ? new WarunkiKredytu(z.KredytWkladWlasny ?? 0m, z.KredytProwizja ?? 0m, z.KredytOprocentowanie!.Value, kr) : null,
            z.LeasingRaty is { } lr ? new WarunkiLeasingu(z.LeasingWplata ?? 0m, z.LeasingWykup ?? 0m, z.LeasingOprocentowanie!.Value, lr) : null);
        var leasing = (await reguly.ForAsync(z.Data, cancellationToken).ConfigureAwait(false)).Get(SymulacjeRuleKeys.Leasing);
        var widziSrodki = (await uprawnienia.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes.Contains("srodki-trwale.odczyt") == true;
        var warianty = new List<WariantZakupuDto>();
        var pominiete = new List<PominietyWariantDto>();
        foreach (var f in finansowania.OrderBy(f => f.Kolejnosc))
        {
            if (f.Raty(warunki) is not { } raty)
            {
                continue;
            }

            var nazwa = translator.T($"symzakup.finansowanie.{f.Kod}");
            if (f.MinimalnyOkres)
            {
                if (leasing.IsFailure)
                {
                    pominiete.Add(new PominietyWariantDto(nazwa, null, translator.Translate(leasing.Error)));
                    continue;
                }

                var minimum = (int)Math.Ceiling(1200m / stawka!.Value * leasing.Value.MinProcentOkresuAmortyzacji / 100m);
                if (raty < minimum)
                {
                    pominiete.Add(new PominietyWariantDto(nazwa, null, translator.T("symzakup.pominiety.krotki_leasing", minimum)));
                    continue;
                }
            }

            var przeplywy = f.Przeplywy(przedmiot, warunki);
            var skladnik = f.Amortyzacja(przedmiot, warunki);
            IReadOnlyList<Amortyzacja?> metody = [null];
            if (skladnik is not null)
            {
                // Dla wykupu wystarczy pierwsza dostępna metoda, a jego niedostępne metody nie są wariantami zakupu.
                var dostepne = await MetodyAsync(
                    slowniki.Value.Metody, symbol, stawka!.Value, z.Uzywany || !skladnik.PorownajMetody, skladnik, widziSrodki, skladnik.PorownajMetody ? p => pominiete.Add(p with { Finansowanie = nazwa }) : null,
                    cancellationToken).ConfigureAwait(false);
                metody = skladnik.PorownajMetody ? [.. dostepne] : [dostepne.Count > 0 ? dostepne[0] : null];
            }

            foreach (var m in metody)
            {
                var w = Domain.Symulacje.SymulacjaZakupu.Oblicz(
                    przedmiot, przeplywy, m?.Plan ?? [], skladnik?.Wartosc ?? 0m, z.Lata, forma, podstawa.Value.Dane, podstawa.Value.Zasady);
                var uwagi = new List<string>();
                if (skladnik is { PorownajMetody: false } && m is not null)
                {
                    uwagi.Add(translator.T("symzakup.uwaga.wykup", m.Nazwa));
                }
                else if (m is { Oswiadczenia.Count: > 0 })
                {
                    uwagi.Add(translator.T("symzakup.uwaga.oswiadczenia", string.Join("; ", m.Oswiadczenia.Select(o => translator.T($"st.oswiadczenie.{o}")))));
                }

                if (w.Lata.Where(r => r.Strata).Select(r => r.Rok).ToList() is { Count: > 0 } straty)
                {
                    uwagi.Add(translator.T("symzakup.uwaga.strata", string.Join(", ", straty)));
                }

                if (w.KosztPozniej > 0m)
                {
                    uwagi.Add(translator.T("symzakup.uwaga.koszt_pozniej", translator.FormatMoney(w.KosztPozniej, "PLN")));
                }

                var pokazMetode = skladnik is { PorownajMetody: true } && m is not null;
                warianty.Add(new WariantZakupuDto(
                    f.Kod, nazwa, pokazMetode ? m!.Metoda : null, pokazMetode ? m!.Nazwa : null, w.Zaplata, w.VatOdliczony, w.Koszt, w.MniejPodatku, w.MniejZdrowotnej, w.KosztPoPodatkach, w.KosztPozniej,
                    [.. w.Lata.Select(r => new RokZakupuDto(r.Rok, r.Zaplata, r.VatOdliczony, r.Koszt, r.MniejPodatku, r.MniejZdrowotnej, r.Strata))], uwagi));
            }
        }

        return new SymulacjaZakupuDto(
            z.Data, z.Lata, forma.Forma, translator.T($"symzakup.forma.{forma.Forma}"), podstawa.Value.Dane.Przychod, podstawa.Value.Dane.Koszty, z.CenaNetto + przedmiot.Vat(z.CenaNetto), stawka!.Value,
            [.. warianty.OrderBy(w => w.KosztPoPodatkach)], pominiete, [.. ostrzezenia.Distinct(StringComparer.Ordinal)],
            [.. Zalozenia.Select(k => translator.T($"symzakup.zalozenie.{k}"))],
            translator.T("pit.symulacja.zastrzezenie"));
    }

    /// <summary>Podana stawka musi być w Wykazie dla symbolu; bez niej — najdokładniejsza pozycja, a z kilku równie dokładnych najniższa.</summary>
    private decimal? StawkaWykazu(IReadOnlyList<PozycjaWykazuStawek> wykaz, string symbol, decimal? podana, List<string> ostrzezenia)
    {
        var kandydaci = PozycjaWykazuStawek.Dla(wykaz, symbol);
        if (podana is { } p)
        {
            return kandydaci.Any(k => k.Stawka == p) && p > 0m ? p : null;
        }

        var dokladne = kandydaci.Where(k => k.Stawka > 0m).GroupBy(k => k.Symbol.Length).OrderByDescending(g => g.Key).FirstOrDefault()?.Select(k => k.Stawka).Distinct().Order().ToList();
        if (dokladne is not { Count: > 0 })
        {
            return null;
        }

        if (dokladne.Count > 1)
        {
            ostrzezenia.Add(translator.T("symzakup.uwaga.kilka_stawek", string.Join(", ", dokladne.Select(d => translator.FormatNumber(d)))));
        }

        return dokladne[0];
    }

    private async Task<Result<(decimal ProcentVat, decimal? Limit)>> PojazdAsync(
        ZalozeniaZakupu z, string symbol, List<string> ostrzezenia, Action<string, string> blad, CancellationToken ct)
    {
        var r = await pojazdy.NaDzienAsync(z.Data, ct).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return string.IsNullOrWhiteSpace(z.RodzajPojazdu) ? (100m, null) : r.Error;
        }

        if (string.IsNullOrWhiteSpace(z.RodzajPojazdu))
        {
            if (r.Value.Zasady.SymboleKst.Contains(symbol, StringComparer.Ordinal))
            {
                blad("rodzajPojazdu", "symzakup.blad.rodzaj_pojazdu");
            }

            return (100m, null);
        }

        if (r.Value.Rodzaje.FirstOrDefault(x => x.Kod == z.RodzajPojazdu) is not { } rodzaj)
        {
            blad("rodzajPojazdu", "symzakup.blad.rodzaj_pojazdu");
            return (100m, null);
        }

        var procent = rodzaj.VatOgraniczony && !z.WylacznieWFirmie ? r.Value.Zasady.ProcentVatMieszany : 100m;
        if (rodzaj.VatOgraniczony && z.WylacznieWFirmie)
        {
            ostrzezenia.Add(translator.T("symzakup.uwaga.wylacznie"));
        }

        if (!rodzaj.Osobowy)
        {
            return (procent, null);
        }

        if (string.IsNullOrWhiteSpace(z.Naped) || !r.Value.Napedy.Contains(z.Naped, StringComparer.Ordinal) || LimitWartosciPojazdu.Dla(r.Value.Limity, z.Naped, z.EmisjaCo2) is not { } limit)
        {
            blad("naped", "symzakup.blad.naped");
            return (procent, null);
        }

        ostrzezenia.Add(translator.T("symzakup.uwaga.limit_auta", translator.FormatMoney(limit.Kwota, "PLN")));
        if (z.EmisjaCo2 is null && r.Value.Limity.Any(l => l.EmisjaPonizej is not null && l.Kwota > limit.Kwota && l.Pasuje(z.Naped, 0)))
        {
            ostrzezenia.Add(translator.T("symzakup.uwaga.brak_emisji"));
        }

        return (procent, limit.Kwota);
    }

    /// <summary>Metody, które przyjęłaby karta środka trwałego o tej wartości — sprawdza je ta sama walidacja, więc symulacja nie obieca metody odrzuconej przy zakupie.</summary>
    private async Task<IReadOnlyList<Amortyzacja>> MetodyAsync(
        IReadOnlyList<MetodaAmortyzacji> metody, string symbol, decimal stawka, bool uzywany, SkladnikAmortyzowany skladnik, bool widziSrodki, Action<PominietyWariantDto>? pominiety, CancellationToken ct)
    {
        // Karta próbna nigdy nie trafia do repozytorium; encja wymaga tylko niepustego identyfikatora.
        var probna = ids.NewId();
        var wynik = new List<Amortyzacja>();
        foreach (var m in metody.Where(m => m.Rodzaje.Contains(RodzajSrodkaTrwalego.SrodekTrwaly) && m.Obejmuje(symbol)).OrderByDescending(m => m.Algorytm == AlgorytmAmortyzacji.Jednorazowy && !m.LimitRoczny))
        {
            if (m.WymaganeOswiadczenia?.Contains(uzywany ? Nowy : Uzywany) == true)
            {
                continue;
            }

            Error? powod = null;
            SrodekTrwaly? karta = null;
            IReadOnlyList<WariantMetodyAmortyzacji?> warianty = m.Warianty is { Count: > 0 } v ? [.. v] : [null];
            foreach (var w in warianty)
            {
                var dto = new DaneSrodkaTrwalegoDto(
                    RodzajSrodkaTrwalego.SrodekTrwaly, "-", "-", symbol, skladnik.Data, skladnik.Data, skladnik.Data, skladnik.Wartosc, null, m.Kod, w?.Kod, m.StawkaZWykazu ? stawka : null,
                    m.Algorytm == AlgorytmAmortyzacji.Degresywny ? m.MaksWspolczynnik : null, w?.MinMiesiecy is { } min ? Math.Round(1200m / min, 2, MidpointRounding.ToZero) : null,
                    Oswiadczenia: m.WymaganeOswiadczenia);
                var kontekst = await SrodkiTrwaleSupport.KontekstAsync(reguly, kst, srodki, dto, null, ct).ConfigureAwait(false);
                var k = kontekst.IsFailure
                    ? kontekst.Error
                    : SrodekTrwaly.Przyjmij(new SrodekTrwalyId(probna), new TenantId(probna), dto.DoDomeny(), kontekst.Value, czas.GetUtcNow());
                if (k.IsSuccess)
                {
                    karta = k.Value;
                    break;
                }

                powod = k.Error;
            }

            var nazwa = translator.T($"st.metoda.{m.Kod}");
            if (karta is not null)
            {
                wynik.Add(new Amortyzacja(m.Kod, nazwa, karta.Plan(), m.WymaganeOswiadczenia ?? []));
            }
            else
            {
                // Powód bywa szczegółem z ewidencji (ile limitu już wykorzystano), więc widzi go tylko osoba z dostępem do niej.
                pominiety?.Invoke(new PominietyWariantDto(
                    string.Empty, nazwa,
                    widziSrodki && powod?.Details is { Count: > 0 } d ? string.Join(" ", d.Values.SelectMany(x => x)) : translator.T("symzakup.pominiety.metoda")));
            }
        }

        return wynik;
    }
}
