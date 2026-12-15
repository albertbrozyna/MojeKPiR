using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

public readonly record struct WpisKpirId(Guid Value) : IStronglyTypedId;

[EventContract("kpir.entry_created", 1)]
public sealed record WpisKpirUtworzony(Guid TenantId, Guid WpisId) : IDomainEvent;

[EventContract("kpir.entry_changed", 1)]
public sealed record WpisKpirZmieniony(Guid TenantId, Guid WpisId) : IDomainEvent;

[EventContract("kpir.entry_posted", 1)]
public sealed record WpisKpirZaksiegowany(Guid TenantId, Guid WpisId, int Rok, int Lp) : IDomainEvent;

[EventContract("kpir.entry_content_corrected", 1)]
public sealed record WpisKpirTrescSkorygowana(Guid TenantId, Guid WpisId, int Wersja) : IDomainEvent;

/// <summary>Bufor (zapis roboczy, zmienialny i usuwalny) → księga (zapis z Lp, niezmienialny co do kwot i daty).</summary>
public enum StatusWpisuKpir
{
    Roboczy = 1,
    Zaksiegowany = 2,
}

public enum RodzajWpisuKpir
{
    Zwykly = 1,

    /// <summary>Zapis odwracający kwoty zaksięgowanego zapisu (znak minus — § 6 ust. 2 rozporządzenia).</summary>
    Storno = 2,
}

/// <summary>
/// Dane zapisu w kategoriach wzoru księgi (reguła <c>kpir.wzor</c> na dzień zdarzenia): wartości pól tekstowych i kwot są kluczowane kodem pola wzoru,
/// więc zmiana wzoru nie wymaga zmiany kodu. Kwoty zawsze w PLN (§ 6 ust. 1); zapis zmniejszający — ze znakiem minus.
/// </summary>
public sealed record DaneWpisuKpir(
    DateOnly DataZdarzenia,
    bool Zbiorczy,
    IReadOnlyDictionary<string, string?>? Teksty,
    string? KodKrajuIdentyfikatora,
    IReadOnlyDictionary<string, decimal>? Kwoty,
    string? PodstawaDowoduWewnetrznego = null,
    IReadOnlyDictionary<string, string?>? DaneDowoduWewnetrznego = null);

/// <summary>Treść zapisu bez kwot i daty — przedmiot korekty treści zaksięgowanego zapisu (§ 6 ust. 2 pkt 1).</summary>
public sealed record TrescWpisuKpir(
    IReadOnlyDictionary<string, string?>? Teksty,
    string? KodKrajuIdentyfikatora,
    string? PodstawaDowoduWewnetrznego = null,
    IReadOnlyDictionary<string, string?>? DaneDowoduWewnetrznego = null);

/// <summary>Poprzednia treść zapisu zachowywana przy korekcie treści (historia wersji — dane, nie tylko dziennik audytu).</summary>
public sealed record MigawkaTresciKpir(
    int Wersja,
    IReadOnlyDictionary<string, string> Teksty,
    string? KodKrajuIdentyfikatora,
    string? PodstawaDowoduWewnetrznego,
    IReadOnlyDictionary<string, string> DaneDowoduWewnetrznego);

/// <summary>
/// Zapis podatkowej księgi przychodów i rozchodów (ADR-031). Kwoty i pola tekstowe wg wzoru obowiązującego w dniu zdarzenia; pola wyliczane
/// (np. „razem przychód”) liczy domena z <see cref="PoleKpir.SumaZ"/>. Po zaksięgowaniu zapis dostaje Lp roczną i miesięczną; kwot i daty nie można już
/// zmienić (storno lub zapis korygujący), a treść (kontrahent, dowód, opis, uwagi) — tylko korektą treści z uzasadnieniem i historią wersji.
/// </summary>
public sealed partial class WpisKpir : AggregateRoot<WpisKpirId>, ITenantOwned
{
    public const int MaksymalnaDlugoscTekstu = 1000;
    public const int MaksymalnaDlugoscNumeruKsef = 64;
    public const int MaksymalnaDlugoscIdentyfikatora = 32;
    public const int MaksymalnaDlugoscUzasadnienia = 500;
    public const int MaksymalnaLiczbaDanychDowodu = 20;
    public const int MaksymalnaDlugoscDanejDowodu = 200;
    public const decimal MaksymalnaKwota = 999_999_999_999.99m;

    private Dictionary<string, string> _teksty = [];
    private Dictionary<string, decimal> _kwoty = [];
    private Dictionary<string, string> _daneDowodu = [];

    private WpisKpir()
        : base(new WpisKpirId(Guid.AllBitsSet))
    {
    }

    private WpisKpir(WpisKpirId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public StatusWpisuKpir Status { get; private set; }

    public RodzajWpisuKpir Rodzaj { get; private set; }

    /// <summary>Wersja wzoru (<see cref="WzorKpir.Wersja"/>), wg której zapis zwalidowano.</summary>
    public string WersjaWzoru { get; private set; } = string.Empty;

    public DateOnly DataZdarzenia { get; private set; }

    public int Rok { get; private set; }

    public int Miesiac { get; private set; }

    /// <summary>Liczba porządkowa w roku (kol. 1) — nadawana przy księgowaniu, ciągła w roku.</summary>
    public int? Lp { get; private set; }

    /// <summary>Liczba porządkowa w miesiącu (wydruk miesięczny).</summary>
    public int? LpMiesiac { get; private set; }

    /// <summary>Zapis zbiorczy (zestawienie sprzedaży, raport fiskalny) — bez danych dowodu i kontrahenta (objaśnienie 1 wzoru).</summary>
    public bool Zbiorczy { get; private set; }

    public IReadOnlyDictionary<string, string> Teksty => _teksty;

    public string? KodKrajuIdentyfikatora { get; private set; }

    /// <summary>Kwoty w PLN wg kodów pól wzoru, łącznie z polami wyliczanymi; zera pomijane.</summary>
    public IReadOnlyDictionary<string, decimal> Kwoty => _kwoty;

    /// <summary>Kod podstawy dowodu wewnętrznego (§ 8 ust. 2, słownik <c>kpir.podstawy_dowodu_wewnetrznego</c>) albo <c>null</c>.</summary>
    public string? PodstawaDowoduWewnetrznego { get; private set; }

    public IReadOnlyDictionary<string, string> DaneDowoduWewnetrznego => _daneDowodu;

    /// <summary>Dla storna — zapis stornowany.</summary>
    public Guid? PowiazanyWpisId { get; private set; }

    /// <summary>Uzasadnienie storna (poza kolumnami księgi).</summary>
    public string? Uzasadnienie { get; private set; }

    /// <summary>Wersja treści: 1 przy utworzeniu, +1 przy każdej korekcie treści zaksięgowanego zapisu.</summary>
    public int WersjaTresci { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? ZaksiegowanoO { get; private set; }

    public static Result<WpisKpir> Utworz(
        WpisKpirId id, TenantId tenantId, WzorKpir wzor, DaneWpisuKpir dane, PodstawaDowoduWewnetrznego? podstawa, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var wpis = new WpisKpir(id)
        {
            TenantId = tenantId, Status = StatusWpisuKpir.Roboczy, Rodzaj = RodzajWpisuKpir.Zwykly, WersjaTresci = 1, UtworzonoO = teraz,
        };
        var wynik = wpis.Ustaw(wzor, dane, podstawa);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        wpis.Raise(new WpisKpirUtworzony(tenantId.Value, id.Value));
        return wpis;
    }

    public Result Zmien(WzorKpir wzor, DaneWpisuKpir dane, PodstawaDowoduWewnetrznego? podstawa)
    {
        ArgumentNullException.ThrowIfNull(dane);
        if (Status != StatusWpisuKpir.Roboczy)
        {
            return Error.BusinessRule("kpir.wpis_zaksiegowany", "Zaksięgowanego zapisu nie można zmienić — użyj korekty treści albo storna.");
        }

        var wynik = Ustaw(wzor, dane, podstawa);
        if (wynik.IsSuccess)
        {
            Raise(new WpisKpirZmieniony(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    public Result MoznaUsunac() => Status == StatusWpisuKpir.Roboczy
        ? Result.Success()
        : Error.BusinessRule("kpir.wpis_zaksiegowany", "Zaksięgowanego zapisu nie można usunąć — użyj storna.");

    /// <summary>Przeniesienie z bufora do księgi z nadaniem Lp (rocznej i miesięcznej).</summary>
    public Result Zaksieguj(int lp, int lpMiesiac, DateTimeOffset teraz)
    {
        if (Status != StatusWpisuKpir.Roboczy)
        {
            return Error.BusinessRule("kpir.wpis_zaksiegowany", "Zapis jest już zaksięgowany.");
        }

        if (lp < 1 || lpMiesiac < 1 || lpMiesiac > lp)
        {
            return Error.Validation("kpir.lp", "Niepoprawna liczba porządkowa zapisu.");
        }

        Status = StatusWpisuKpir.Zaksiegowany;
        Lp = lp;
        LpMiesiac = lpMiesiac;
        ZaksiegowanoO = teraz;
        Raise(new WpisKpirZaksiegowany(TenantId.Value, Id.Value, Rok, lp));
        return Result.Success();
    }

    /// <summary>
    /// Korekta treści zaksięgowanego zapisu (§ 6 ust. 2 pkt 1 — „wpisanie nowej treści zapisu”): zmienia pola tekstowe i dowód wewnętrzny, nigdy kwot ani daty.
    /// Zwraca migawkę poprzedniej treści do zapisania w historii wersji.
    /// </summary>
    public Result<MigawkaTresciKpir> KorygujTresc(WzorKpir wzor, TrescWpisuKpir tresc, PodstawaDowoduWewnetrznego? podstawa, string? uzasadnienie)
    {
        ArgumentNullException.ThrowIfNull(wzor);
        ArgumentNullException.ThrowIfNull(tresc);
        if (Status != StatusWpisuKpir.Zaksiegowany)
        {
            return Error.BusinessRule("kpir.wpis_roboczy", "Zapis roboczy zmienia się bezpośrednio — korekta treści dotyczy zapisów zaksięgowanych.");
        }

        if (Rodzaj == RodzajWpisuKpir.Storno)
        {
            return Error.BusinessRule("kpir.storno_niezmienne", "Treści storna nie koryguje się.");
        }

        var bladUzasadnienia = SprawdzUzasadnienie(uzasadnienie);
        if (bladUzasadnienia is not null)
        {
            return bladUzasadnienia;
        }

        if (wzor.Wersja != WersjaWzoru)
        {
            return Error.BusinessRule("kpir.wzor_inny", "Wzór księgi na dzień zdarzenia różni się od wzoru, wg którego zaksięgowano zapis.");
        }

        var kwotyWejsciowe = _kwoty.Where(k => wzor.Pole(k.Key) is { SumaZ: null or { Count: 0 } }).ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
        var dane = new DaneWpisuKpir(DataZdarzenia, Zbiorczy, tresc.Teksty, tresc.KodKrajuIdentyfikatora, kwotyWejsciowe, tresc.PodstawaDowoduWewnetrznego, tresc.DaneDowoduWewnetrznego);
        var nowe = Normalizuj(wzor, dane, podstawa);
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        var n = nowe.Value;
        if (Rowne(n.Teksty, _teksty) && n.KodKraju == KodKrajuIdentyfikatora && n.Podstawa == PodstawaDowoduWewnetrznego && Rowne(n.DaneDowodu, _daneDowodu))
        {
            return Error.BusinessRule("kpir.korekta_bez_zmian", "Korekta nie zmienia treści zapisu.");
        }

        var migawka = new MigawkaTresciKpir(WersjaTresci, new Dictionary<string, string>(_teksty), KodKrajuIdentyfikatora, PodstawaDowoduWewnetrznego, new Dictionary<string, string>(_daneDowodu));
        _teksty = n.Teksty;
        KodKrajuIdentyfikatora = n.KodKraju;
        PodstawaDowoduWewnetrznego = n.Podstawa;
        _daneDowodu = n.DaneDowodu;
        WersjaTresci++;
        Raise(new WpisKpirTrescSkorygowana(TenantId.Value, Id.Value, WersjaTresci));
        return migawka;
    }

    /// <summary>
    /// Storno: nowy, od razu zaksięgowany zapis z kwotami przeciwnymi (znak minus) i tą samą treścią dowodu; opis wskazuje stornowany zapis.
    /// Treść storna jest walidowana wzorem na dzień storna (handler przekazuje wzór obowiązujący w dniu <paramref name="data"/>).
    /// </summary>
    public static Result<WpisKpir> Storno(
        WpisKpirId id, WpisKpir oryginal, WzorKpir wzor, DateOnly data, string? uzasadnienie, int lp, int lpMiesiac, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(oryginal);
        ArgumentNullException.ThrowIfNull(wzor);
        if (oryginal.Status != StatusWpisuKpir.Zaksiegowany)
        {
            return Error.BusinessRule("kpir.wpis_roboczy", "Zapisu roboczego nie stornuje się — usuń go z bufora.");
        }

        if (oryginal.Rodzaj == RodzajWpisuKpir.Storno)
        {
            return Error.BusinessRule("kpir.storno_storna", "Nie można stornować storna.");
        }

        if (data < oryginal.DataZdarzenia)
        {
            return Error.Validation("kpir.storno_data", "Data storna nie może być wcześniejsza niż data stornowanego zapisu.");
        }

        var bladUzasadnienia = SprawdzUzasadnienie(uzasadnienie);
        if (bladUzasadnienia is not null)
        {
            return bladUzasadnienia;
        }

        var teksty = oryginal._teksty.ToDictionary(t => t.Key, t => (string?)t.Value, StringComparer.Ordinal);
        if (wzor.Pola.FirstOrDefault(p => p.Grupa == GrupaPolaKpir.Opis && p.Rodzaj == RodzajPolaKpir.Tekst) is { } opis)
        {
            var poprzedni = oryginal._teksty.GetValueOrDefault(opis.Kod) ?? string.Empty;
            var tekst = $"Storno zapisu Lp {oryginal.Lp}/{oryginal.Rok}: {poprzedni}";
            teksty[opis.Kod] = tekst.Length > MaksymalnaDlugoscTekstu ? tekst[..MaksymalnaDlugoscTekstu] : tekst;
        }

        var kwoty = oryginal._kwoty.Where(k => wzor.Pole(k.Key) is not { SumaZ.Count: > 0 }).ToDictionary(k => k.Key, k => -k.Value, StringComparer.Ordinal);
        var dane = new DaneWpisuKpir(data, oryginal.Zbiorczy, teksty, oryginal.KodKrajuIdentyfikatora, kwoty);
        var storno = new WpisKpir(id)
        {
            TenantId = oryginal.TenantId, Status = StatusWpisuKpir.Roboczy, Rodzaj = RodzajWpisuKpir.Storno, WersjaTresci = 1, UtworzonoO = teraz,
            PowiazanyWpisId = oryginal.Id.Value, Uzasadnienie = uzasadnienie!.Trim(),
        };
        var ustaw = storno.Ustaw(wzor, dane, null);
        if (ustaw.IsFailure)
        {
            return Error.Validation("kpir.storno_wzor", $"Storna nie da się zapisać wg wzoru obowiązującego w dniu {data:yyyy-MM-dd}.", ustaw.Error.Details)
                .WithArgs(("data", data.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        }

        storno.Raise(new WpisKpirUtworzony(storno.TenantId.Value, id.Value));
        var zaksieguj = storno.Zaksieguj(lp, lpMiesiac, teraz);
        return zaksieguj.IsFailure ? zaksieguj.Error : storno;
    }

    private static Error? SprawdzUzasadnienie(string? uzasadnienie) =>
        string.IsNullOrWhiteSpace(uzasadnienie) || uzasadnienie.Trim().Length is < 5 or > MaksymalnaDlugoscUzasadnienia
            ? Error.Validation(
                "kpir.uzasadnienie", "Uzasadnienie jest wymagane.",
                new Dictionary<string, string[]> { ["uzasadnienie"] = [$"Podaj uzasadnienie (5–{MaksymalnaDlugoscUzasadnienia} znaków)."] })
            : null;

    private static bool Rowne(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    private Result Ustaw(WzorKpir wzor, DaneWpisuKpir dane, PodstawaDowoduWewnetrznego? podstawa)
    {
        ArgumentNullException.ThrowIfNull(wzor);
        var n = Normalizuj(wzor, dane, podstawa);
        if (n.IsFailure)
        {
            return n.Error;
        }

        WersjaWzoru = wzor.Wersja;
        DataZdarzenia = dane.DataZdarzenia;
        Rok = dane.DataZdarzenia.Year;
        Miesiac = dane.DataZdarzenia.Month;
        Zbiorczy = dane.Zbiorczy;
        _teksty = n.Value.Teksty;
        KodKrajuIdentyfikatora = n.Value.KodKraju;
        _kwoty = n.Value.Kwoty;
        PodstawaDowoduWewnetrznego = n.Value.Podstawa;
        _daneDowodu = n.Value.DaneDowodu;
        return Result.Success();
    }

    private sealed record Znormalizowane(
        Dictionary<string, string> Teksty, string? KodKraju, Dictionary<string, decimal> Kwoty, string? Podstawa, Dictionary<string, string> DaneDowodu);

    /// <summary>Walidacja danych zapisu wobec wzoru i objaśnień (zapisy zbiorcze, identyfikator vs nazwa/adres, kolumny wielopolowe, sumy).</summary>
    private static Result<Znormalizowane> Normalizuj(WzorKpir wzor, DaneWpisuKpir d, PodstawaDowoduWewnetrznego? podstawa)
    {
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Blad(string pole, string komunikat) => bledy[pole] = bledy.TryGetValue(pole, out var b) ? [.. b, komunikat] : [komunikat];

        var teksty = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (kod, wartosc) in d.Teksty ?? new Dictionary<string, string?>())
        {
            var pole = wzor.Pole(kod);
            if (pole is null || pole.Rodzaj is not (RodzajPolaKpir.Tekst or RodzajPolaKpir.NumerKsef or RodzajPolaKpir.IdentyfikatorPodatkowy))
            {
                Blad($"teksty.{kod}", "Pole nie istnieje we wzorze księgi albo nie jest polem tekstowym.");
                continue;
            }

            var tekst = wartosc?.Trim();
            if (string.IsNullOrEmpty(tekst))
            {
                continue;
            }

            var limit = pole.Rodzaj switch
            {
                RodzajPolaKpir.NumerKsef => MaksymalnaDlugoscNumeruKsef,
                RodzajPolaKpir.IdentyfikatorPodatkowy => MaksymalnaDlugoscIdentyfikatora,
                _ => MaksymalnaDlugoscTekstu,
            };
            if (tekst.Length > limit || tekst.Any(char.IsControl) && pole.Rodzaj != RodzajPolaKpir.Tekst)
            {
                Blad($"teksty.{kod}", $"Wartość może mieć najwyżej {limit} znaków (bez znaków sterujących).");
                continue;
            }

            teksty[kod] = tekst;
        }

        // Identyfikator podatkowy z kodem kraju (kol. 5 wzoru 2026); dla PL — NIP z sumą kontrolną.
        string? kodKraju = null;
        var identyfikator = wzor.Pola.FirstOrDefault(p => p.Rodzaj == RodzajPolaKpir.IdentyfikatorPodatkowy);
        if (identyfikator is not null && teksty.TryGetValue(identyfikator.Kod, out var numer))
        {
            kodKraju = string.IsNullOrWhiteSpace(d.KodKrajuIdentyfikatora) ? "PL" : d.KodKrajuIdentyfikatora.Trim().ToUpperInvariant();
            if (!FormatKoduKraju().IsMatch(kodKraju))
            {
                Blad("kodKrajuIdentyfikatora", "Kod kraju: dwie litery (ISO 3166-1 alfa-2).");
            }
            else if (kodKraju == "PL")
            {
                var nip = Nip.Create(numer);
                if (nip.IsFailure)
                {
                    Blad($"teksty.{identyfikator.Kod}", nip.Error.Message);
                }
                else
                {
                    teksty[identyfikator.Kod] = nip.Value.Value;
                }
            }
            else if (!FormatIdentyfikatora().IsMatch(numer))
            {
                Blad($"teksty.{identyfikator.Kod}", "Identyfikator: litery, cyfry, spacje i znaki - . /");
            }

            foreach (var pole in wzor.Pola.Where(p => p.PustyGdyIdentyfikator && teksty.ContainsKey(p.Kod)))
            {
                Blad($"teksty.{pole.Kod}", "Przy podanym identyfikatorze podatkowym kontrahenta tej kolumny nie wypełnia się.");
            }
        }
        else if (!string.IsNullOrWhiteSpace(d.KodKrajuIdentyfikatora))
        {
            Blad("kodKrajuIdentyfikatora", "Kod kraju podaje się tylko razem z identyfikatorem podatkowym.");
        }

        if (d.Zbiorczy)
        {
            foreach (var pole in wzor.Pola.Where(p => p.PustyDlaZapisowZbiorczych && teksty.ContainsKey(p.Kod)))
            {
                Blad($"teksty.{pole.Kod}", "W zapisie zbiorczym tej kolumny nie wypełnia się.");
            }
        }
        else if (wzor.Pola.Any(p => p.Grupa == GrupaPolaKpir.Dowod) && !wzor.Pola.Any(p => p.Grupa == GrupaPolaKpir.Dowod && teksty.ContainsKey(p.Kod)))
        {
            Blad("dowod", "Podaj numer dowodu księgowego (lub numer KSeF faktury).");
        }

        foreach (var pole in wzor.Pola.Where(p => p.Grupa == GrupaPolaKpir.Opis && p.Rodzaj == RodzajPolaKpir.Tekst && !teksty.ContainsKey(p.Kod)))
        {
            Blad($"teksty.{pole.Kod}", "Opis zdarzenia gospodarczego jest wymagany.");
        }

        var kwoty = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var (kod, kwota) in d.Kwoty ?? new Dictionary<string, decimal>())
        {
            var pole = wzor.Pole(kod);
            if (pole is not { Rodzaj: RodzajPolaKpir.Kwota } || pole.SumaZ is { Count: > 0 })
            {
                Blad($"kwoty.{kod}", "Pole nie istnieje we wzorze, nie jest kwotą albo jest wyliczane (suma).");
            }
            else if (Math.Abs(kwota) > MaksymalnaKwota || decimal.Round(kwota, 2) != kwota)
            {
                Blad($"kwoty.{kod}", "Kwota w złotych z dokładnością do grosza.");
            }
            else if (kwota != 0m)
            {
                // Skala 2 (grosze) niezależnie od zapisu wejścia — „1000” i „1000.00” to ta sama kwota w księdze i w API.
                kwoty[kod] = kwota + 0.00m;
            }
        }

        if (kwoty.Count == 0 && !bledy.Keys.Any(k => k.StartsWith("kwoty.", StringComparison.Ordinal)))
        {
            Blad("kwoty", "Zapis musi zawierać co najmniej jedną kwotę różną od zera.");
        }

        foreach (var pole in wzor.Pola.Where(p => p.SumaZ is { Count: > 0 }))
        {
            var suma = pole.SumaZ!.Sum(s => kwoty.GetValueOrDefault(s));
            if (suma != 0m)
            {
                kwoty[pole.Kod] = suma;
            }
        }

        // Kolumna z kilkoma polami (np. B+R: opis i wartość) — wypełnia się wszystkie albo żadne (para K_16A/K_16B w JPK).
        foreach (var kolumna in wzor.Pola.GroupBy(p => p.Kolumna).Where(g => g.Count() > 1))
        {
            var wypelnione = kolumna.Count(p => teksty.ContainsKey(p.Kod) || kwoty.ContainsKey(p.Kod));
            if (wypelnione > 0 && wypelnione < kolumna.Count())
            {
                Blad(kolumna.First().Kod, $"Kolumna {kolumna.Key}: wypełnij wszystkie jej pola albo żadne.");
            }
        }

        var daneDowodu = new Dictionary<string, string>(StringComparer.Ordinal);
        var kodPodstawy = string.IsNullOrWhiteSpace(d.PodstawaDowoduWewnetrznego) ? null : d.PodstawaDowoduWewnetrznego.Trim();
        if (kodPodstawy is null)
        {
            if (d.DaneDowoduWewnetrznego is { Count: > 0 } && d.DaneDowoduWewnetrznego.Values.Any(v => !string.IsNullOrWhiteSpace(v)))
            {
                Blad("daneDowoduWewnetrznego", "Dane dowodu wewnętrznego podaje się razem z jego podstawą.");
            }
        }
        else if (podstawa is null || podstawa.Kod != kodPodstawy)
        {
            Blad("podstawaDowoduWewnetrznego", "Nieznana podstawa dowodu wewnętrznego (§ 8 ust. 2 rozporządzenia).");
        }
        else
        {
            foreach (var (klucz, wartosc) in d.DaneDowoduWewnetrznego ?? new Dictionary<string, string?>())
            {
                var w = wartosc?.Trim();
                if (string.IsNullOrEmpty(w))
                {
                    continue;
                }

                if (!FormatKlucza().IsMatch(klucz) || w.Length > MaksymalnaDlugoscDanejDowodu)
                {
                    Blad($"daneDowoduWewnetrznego.{klucz}", $"Klucz: małe litery, cyfry i _; wartość najwyżej {MaksymalnaDlugoscDanejDowodu} znaków.");
                    continue;
                }

                daneDowodu[klucz] = w;
            }

            if (daneDowodu.Count > MaksymalnaLiczbaDanychDowodu)
            {
                Blad("daneDowoduWewnetrznego", $"Najwyżej {MaksymalnaLiczbaDanychDowodu} danych dowodu.");
            }

            foreach (var wymagane in (podstawa.WymaganePola ?? []).Where(w => !daneDowodu.ContainsKey(w)))
            {
                Blad($"daneDowoduWewnetrznego.{wymagane}", "Dana wymagana dla tej podstawy dowodu wewnętrznego (§ 8 ust. 3).");
            }
        }

        return bledy.Count > 0
            ? Error.Validation("kpir.wpis_niepoprawny", "Zapis księgi jest niezgodny ze wzorem lub objaśnieniami.", bledy)
            : new Znormalizowane(teksty, kodKraju, kwoty, kodPodstawy, daneDowodu);
    }

    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex FormatKoduKraju();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 .\-/]*$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex FormatIdentyfikatora();

    [GeneratedRegex("^[a-z][a-z0-9_]{0,39}$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex FormatKlucza();
}
