using System.Globalization;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Application.Przelewy;

internal static class Ustalenia
{
    public static readonly IReadOnlyList<UstaleniePrzelewu> Brak = [];

    public static IReadOnlyList<UstaleniePrzelewu> Jedno(string kod, params (string Nazwa, string Wartosc)[] argumenty) =>
        [new(kod, argumenty.Length == 0 ? null : argumenty.ToDictionary(a => a.Nazwa, a => a.Wartosc))];

    public static string Kwota(decimal k) => k.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Dzien(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>Czy przelew da się w ogóle zapisać w wybranym formacie. Kod błędu formatu bez przedrostka jest kodem wyniku.</summary>
internal sealed class FormatPliku : IWeryfikacjaPrzedPlatnoscia
{
    private const string Przedrostek = "przelewy.";

    public int Kolejnosc => 10;

    public IReadOnlyList<KodSprawdzenia> Kody { get; } =
    [
        new("format_rachunek", PoziomSprawdzenia.Blokada), new("format_nazwa", PoziomSprawdzenia.Blokada), new("format_kwota", PoziomSprawdzenia.Blokada),
        new("format_tytul", PoziomSprawdzenia.Blokada), new("format_mpp", PoziomSprawdzenia.Blokada), new("format_podatek", PoziomSprawdzenia.Blokada),
        new("format_symbol", PoziomSprawdzenia.Blokada), new("format_rodzaj", PoziomSprawdzenia.Blokada),
    ];

    public Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken) =>
        Task.FromResult(przelew.BladFormatu is { } b
            ? Ustalenia.Jedno(b.Code.StartsWith(Przedrostek, StringComparison.Ordinal) ? b.Code[Przedrostek.Length..] : b.Code) : Ustalenia.Brak);
}

/// <summary>Zobowiązanie nadal istnieje i nie zapłacimy więcej, niż wynosi — licząc też tę samą zapłatę w plikach, które już powstały.</summary>
internal sealed class StanZobowiazania : IWeryfikacjaPrzedPlatnoscia
{
    private const string Nieaktualny = "rozrachunek_nieaktualny";
    private const string PonadSaldo = "kwota_ponad_saldo";
    private const string DuplikatPonadSaldo = "duplikat_ponad_saldo";
    private const string Duplikat = "duplikat";

    public int Kolejnosc => 20;

    public IReadOnlyList<KodSprawdzenia> Kody =>
    [
        new(Nieaktualny, PoziomSprawdzenia.Blokada), new(PonadSaldo, PoziomSprawdzenia.Blokada), new(DuplikatPonadSaldo, PoziomSprawdzenia.Blokada),
        new(Duplikat, PoziomSprawdzenia.Ostrzezenie, Regulowany: true),
    ];

    public Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken) => Task.FromResult(Sprawdz(kontekst, przelew));

    private static IReadOnlyList<UstaleniePrzelewu> Sprawdz(KontekstSprawdzenia k, DanePrzelewu p)
    {
        if (p.Pozycja.Rodzaj != RodzajPrzelewu.Rozrachunek)
        {
            return Ustalenia.Brak;
        }

        if (p.Rozrachunek is not { Anulowany: false, Rodzaj: RodzajRozrachunku.Zobowiazanie } r || r.KontrahentId != p.Pozycja.KontrahentId)
        {
            return Ustalenia.Jedno(Nieaktualny);
        }

        var wTejPaczce = k.Paczka.Pozycje.Where(x => x.RozrachunekId == r.Id.Value).Sum(x => x.Kwota);
        if (wTejPaczce > r.Saldo)
        {
            return Ustalenia.Jedno(PonadSaldo, ("saldo", Ustalenia.Kwota(r.Saldo)));
        }

        var inne = k.InnePaczki.Where(x => x.RozrachunekId == r.Id.Value).ToList();
        if (inne.Count == 0)
        {
            return Ustalenia.Brak;
        }

        var wPlikach = inne.Where(x => x.Stan == StanPaczki.Wygenerowana).ToList();
        var kod = wPlikach.Count > 0 && wPlikach.Sum(x => x.Kwota) + wTejPaczce > r.Saldo ? DuplikatPonadSaldo : Duplikat;
        var pokaz = kod == DuplikatPonadSaldo ? wPlikach : inne;
        return Ustalenia.Jedno(kod, ("paczki", string.Join(", ", pokaz.Select(x => x.Nazwa ?? Ustalenia.Dzien(x.DataRealizacji)).Distinct())), ("kwota", Ustalenia.Kwota(pokaz.Sum(x => x.Kwota))));
    }
}

/// <summary>W sobotę, niedzielę i święto banki nie rozliczają zwykłych przelewów, więc pieniądze dotrą później, niż wynika z daty — ważne przy podatkach i terminach płatności.</summary>
internal sealed class DzienRealizacji(DniWolneKatalog dniWolne) : IWeryfikacjaPrzedPlatnoscia
{
    private const string Kod = "dzien_wolny";

    public int Kolejnosc => 25;

    public IReadOnlyList<KodSprawdzenia> Kody => [new(Kod, PoziomSprawdzenia.Ostrzezenie, Regulowany: true)];

    public Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var data = kontekst.Paczka.DataRealizacji;
        return Task.FromResult(DzienRoboczy.Roboczy(data, dniWolne.CzyWolny)
            ? Ustalenia.Brak
            : Ustalenia.Jedno(Kod, ("dzien", Ustalenia.Dzien(data)), ("nastepny", Ustalenia.Dzien(DzienRoboczy.Dodaj(data, 1, dniWolne.CzyWolny)))));
    }
}

/// <summary>Ten sam podatek albo składki za ten sam okres w innej paczce lub dwa razy w tej.</summary>
internal sealed class DuplikatPubliczny : IWeryfikacjaPrzedPlatnoscia
{
    private const string Kod = "duplikat_publiczny";

    public int Kolejnosc => 30;

    public IReadOnlyList<KodSprawdzenia> Kody => [new(Kod, PoziomSprawdzenia.Blad, Regulowany: true)];

    public Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        ArgumentNullException.ThrowIfNull(przelew);
        var p = przelew.Pozycja;
        var powtorzony = p.Okres is not null
            && (kontekst.Paczka.Pozycje.Any(x => x.Id != p.Id && (x.Rodzaj, x.Symbol, x.Okres) == (p.Rodzaj, p.Symbol, p.Okres))
                || kontekst.InnePaczki.Any(x => (x.Rodzaj, x.Symbol, x.Okres) == (p.Rodzaj, p.Symbol, p.Okres)));
        return Task.FromResult(powtorzony ? Ustalenia.Jedno(Kod, ("okres", p.Okres!)) : Ustalenia.Brak);
    }
}

/// <summary>
/// Podmiana rachunku: rachunek usunięty z kartoteki po dodaniu do paczki blokuje, a dodany niedawno wymaga ponownego potwierdzenia tożsamości przy tworzeniu pliku.
/// Wagi można podnieść do błędu, ale samego potwierdzenia nie da się wyłączyć.
/// </summary>
internal sealed class ZmianaRachunku(IBusinessCalendar kalendarz) : IWeryfikacjaPrzedPlatnoscia
{
    private const string Usuniety = "rachunek_usuniety";
    private const string Nowy = "rachunek_nowy";

    public int Kolejnosc => 40;

    public IReadOnlyList<KodSprawdzenia> Kody => [new(Usuniety, PoziomSprawdzenia.Blokada), new(Nowy, PoziomSprawdzenia.Ostrzezenie, Regulowany: true)];

    public Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        ArgumentNullException.ThrowIfNull(przelew);
        if (przelew.Pozycja.RachunekKontrahentaId is null)
        {
            return Task.FromResult(Ustalenia.Brak);
        }

        if (przelew.Rachunek is not { } r)
        {
            return Task.FromResult(Ustalenia.Jedno(Usuniety));
        }

        var dodano = kalendarz.ToBusinessDate(r.DodanoO);
        return Task.FromResult<IReadOnlyList<UstaleniePrzelewu>>(
            dodano > kontekst.Dzis.AddDays(-kontekst.Ustawienia.DniNowegoRachunku)
                ? [new(Nowy, new Dictionary<string, string> { ["dzien"] = Ustalenia.Dzien(dodano), ["rachunek"] = r.NumerMaskowany }, StepUp: true)]
                : []);
    }
}

/// <summary>
/// Rachunek w wykazie podatników VAT na dzień zlecenia. Skutki zapłaty poza wykaz (art. 117ba Ordynacji podatkowej) dotyczą transakcji ponad limit z art. 19 Prawa przedsiębiorców,
/// więc poniżej limitu to ostrzeżenie. Brak odpowiedzi nigdy nie znaczy „w porządku”.
/// </summary>
internal sealed class WykazPodatnikowVat(SprawdzanieKontrahentow sprawdzanie, WartoscTransakcji wartosc) : IWeryfikacjaPrzedPlatnoscia
{
    private const string Potwierdzony = "wykaz_potwierdzony";
    private const string Spoza = "wykaz_spoza";
    private const string SpozaDoLimitu = "wykaz_spoza_do_limitu";
    private const string Niepodatnik = "wykaz_niepodatnik";
    private const string Niedostepny = "wykaz_niedostepny";
    private const string NiedostepnyDoLimitu = "wykaz_niedostepny_do_limitu";
    private const string BrakNip = "wykaz_brak_nip";

    public int Kolejnosc => 50;

    public IReadOnlyList<KodSprawdzenia> Kody =>
    [
        new(Potwierdzony, PoziomSprawdzenia.Ok), new(Spoza, PoziomSprawdzenia.Blad, Regulowany: true), new(SpozaDoLimitu, PoziomSprawdzenia.Ostrzezenie, Regulowany: true),
        new(Niepodatnik, PoziomSprawdzenia.Ostrzezenie, Regulowany: true), new(Niedostepny, PoziomSprawdzenia.Blad, Regulowany: true),
        new(NiedostepnyDoLimitu, PoziomSprawdzenia.Ostrzezenie, Regulowany: true), new(BrakNip, PoziomSprawdzenia.Ostrzezenie, Regulowany: true),
    ];

    public async Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        ArgumentNullException.ThrowIfNull(przelew);
        if (przelew is not { Kontrahent: { } k, Rachunek: { } r, Rozrachunek: { } rozrachunek })
        {
            return Ustalenia.Brak;
        }

        if (k.Nip is null)
        {
            return Ustalenia.Jedno(BrakNip);
        }

        var limit = kontekst.Reguly.Get(PlatnosciRuleKeys.LimitGotowki);
        var ponadLimit = limit.IsFailure || await wartosc.WZlotychAsync(rozrachunek, cancellationToken).ConfigureAwait(false) > limit.Value;
        var dzien = ("dzien", Ustalenia.Dzien(kontekst.Dzis));
        var dowod = await sprawdzanie.RachunekAsync(k, r, kontekst.Dzis, cancellationToken).ConfigureAwait(false);
        if (dowod.IsFailure || dowod.Value.Nieaktualna || dowod.Value.Wynik == WynikWeryfikacji.Nieustalony)
        {
            return Ustalenia.Jedno(ponadLimit ? Niedostepny : NiedostepnyDoLimitu, dzien);
        }

        return dowod.Value.Wynik == WynikWeryfikacji.Potwierdzony ? Ustalenia.Jedno(Potwierdzony, dzien, ("identyfikator", dowod.Value.IdentyfikatorZapytania ?? "—"))
            : dowod.Value.KodStatusu is not null and not StatusWykazu.Czynny ? Ustalenia.Jedno(Niepodatnik, dzien)
            : Ustalenia.Jedno(ponadLimit ? Spoza : SpozaDoLimitu, dzien);
    }
}

/// <summary>
/// Mechanizm podzielonej płatności: obowiązkowy dla faktur ponad próg z towarami lub usługami z załącznika nr 15 (art. 108a ust. 1a ustawy o VAT). Czy faktura ich dotyczy,
/// mówi oznaczenie dostawcy; bez niego przy dużej kwocie program tylko prosi o sprawdzenie.
/// </summary>
internal sealed class PodzielonaPlatnosc : IWeryfikacjaPrzedPlatnoscia
{
    private const string Wymagany = "mpp_wymagany";
    private const string Zalecany = "mpp_zalecany";
    private const string DoSprawdzenia = "mpp_do_sprawdzenia";
    private const string BrakRachunkuVat = "mpp_brak_rachunku_vat";
    private const string NadawcaVat = "nadawca_rachunek_vat";

    public int Kolejnosc => 60;

    public IReadOnlyList<KodSprawdzenia> Kody =>
    [
        new(Wymagany, PoziomSprawdzenia.Blad, Regulowany: true), new(Zalecany, PoziomSprawdzenia.Ostrzezenie, Regulowany: true), new(DoSprawdzenia, PoziomSprawdzenia.Ostrzezenie, Regulowany: true),
        new(BrakRachunkuVat, PoziomSprawdzenia.Ostrzezenie, Regulowany: true), new(NadawcaVat, PoziomSprawdzenia.Blokada),
    ];

    public Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken) => Task.FromResult(Sprawdz(kontekst, przelew));

    private static IReadOnlyList<UstaleniePrzelewu> Sprawdz(KontekstSprawdzenia k, DanePrzelewu p)
    {
        // Zlecenie wychodzi zawsze z rachunku rozliczeniowego — bank sam pobiera VAT z powiązanego rachunku VAT.
        if (k.Nadawca?.RachunekVat == true)
        {
            return Ustalenia.Jedno(NadawcaVat);
        }

        if (p.Pozycja.Mpp)
        {
            return k.RachunkiFirmy.Any(r => r.RachunekVat) ? Ustalenia.Brak : Ustalenia.Jedno(BrakRachunkuVat);
        }

        if (p.Dokument is not { VatRazem: > 0m } d || !Nip.Create(d.DostawcaNip).IsSuccess)
        {
            return Ustalenia.Brak;
        }

        var prog = k.Reguly.Get(FakturaRuleKeys.Zasady);
        var ponadProg = prog.IsFailure || d.BruttoRazem > prog.Value.ProgMppNaleznoscOgolem;
        return (d.MechanizmPodzielonejPlatnosci, ponadProg) switch
        {
            (true, true) => Ustalenia.Jedno(Wymagany),
            (true, false) => Ustalenia.Jedno(Zalecany),
            (false, true) => Ustalenia.Jedno(DoSprawdzenia),
            _ => Ustalenia.Brak,
        };
    }
}

/// <summary>Numer KSeF w przelewie między podatnikami VAT czynnymi (art. 108g ustawy o VAT; od kiedy — reguła).</summary>
internal sealed class NumerKsefWPrzelewie : IWeryfikacjaPrzedPlatnoscia
{
    private const string BrakNumeru = "ksef_brak_numeru";
    private const string BrakWTytule = "ksef_brak_w_tytule";

    public int Kolejnosc => 70;

    public IReadOnlyList<KodSprawdzenia> Kody => [new(BrakNumeru, PoziomSprawdzenia.Ostrzezenie, Regulowany: true), new(BrakWTytule, PoziomSprawdzenia.Ostrzezenie, Regulowany: true)];

    public Task<IReadOnlyList<UstaleniePrzelewu>> SprawdzAsync(KontekstSprawdzenia kontekst, DanePrzelewu przelew, CancellationToken cancellationToken) => Task.FromResult(Sprawdz(kontekst, przelew));

    private static IReadOnlyList<UstaleniePrzelewu> Sprawdz(KontekstSprawdzenia k, DanePrzelewu p)
    {
        if (!k.FirmaCzynnyVat || p.Dokument is not { VatRazem: not 0m } d || !Nip.Create(d.DostawcaNip).IsSuccess || k.Reguly.Get(PrzelewyRuleKeys.NumerKsefWymagany) is not { IsSuccess: true, Value: true })
        {
            return Ustalenia.Brak;
        }

        var tekst = p.Pozycja.Mpp ? p.Pozycja.NumerDokumentu : p.Pozycja.Tytul;
        return d.NumerKsef is not { } numer ? Ustalenia.Jedno(BrakNumeru)
            : tekst?.Contains(numer, StringComparison.OrdinalIgnoreCase) == true ? Ustalenia.Brak : Ustalenia.Jedno(BrakWTytule, ("numer", numer));
    }
}
