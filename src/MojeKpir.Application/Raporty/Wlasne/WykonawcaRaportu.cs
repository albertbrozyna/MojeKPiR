using System.Globalization;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.Raporty;

/// <summary>
/// Sprawdza i wykonuje raport opisany danymi (ADR-102). Uprawnienia źródła i pól są sprawdzane przy każdym uruchomieniu, a nie tylko przy zapisie;
/// kwot w różnych walutach nie dodaje się do siebie; przekroczony limit danych jest błędem, nie obciętą sumą.
/// </summary>
public sealed class WykonawcaRaportu(ReportSources sources, IOptions<RaportyOptions> options, IBusinessCalendar kalendarz, ITranslator translator)
{
    public const int MaksKolumn = 30;
    public const int MaksFiltrow = 20;
    public const int MaksSortowan = 5;
    public const int MaksDlugoscEtykiety = 100;
    public const int MaksLatOkresu = 10;
    private const int MaksDlugoscWartosci = 200;

    private readonly Dictionary<string, IReadOnlyList<ReportSourceField>> _pola = new(StringComparer.Ordinal);

    private sealed record Kolumna(KolumnaRaportu Definicja, ReportSourceField Pole, ReportColumn Wynik, int Indeks);

    public IReportSource? Zrodlo(string? kod) => sources.Find(kod);

    public async Task<IReadOnlyList<ReportSourceField>> PolaAsync(IReportSource zrodlo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(zrodlo);
        if (!_pola.TryGetValue(zrodlo.Code, out var pola))
        {
            _pola[zrodlo.Code] = pola = await zrodlo.FieldsAsync(ct).ConfigureAwait(false);
        }

        return pola;
    }

    public IReadOnlyList<ReportParameterDefinition> ParametryOkresu(string? okres)
    {
        var (od, @do) = OkresyRaportu.Zakres(okres, kalendarz.Today());
        return
        [
            new("od", translator.T("raport.parametr.od"), ReportParameterType.Date, Required: true, Default: Iso(od)),
            new("do", translator.T("raport.parametr.do"), ReportParameterType.Date, Required: true, Default: Iso(@do)),
        ];
    }

    /// <summary>Parametry uruchomienia: okres źródła i filtry z pytaniem. Nieaktualne filtry (pole zniknęło) są pomijane — błąd zgłosi wykonanie.</summary>
    public IReadOnlyList<ReportParameterDefinition> Parametry(DefinicjaRaportu definicja, IReportSource zrodlo, IReadOnlyList<ReportSourceField> pola)
    {
        ArgumentNullException.ThrowIfNull(definicja);
        ArgumentNullException.ThrowIfNull(zrodlo);
        var wynik = new List<ReportParameterDefinition>();
        if (zrodlo.PeriodField is not null)
        {
            wynik.AddRange(ParametryOkresu(definicja.Okres));
        }

        foreach (var (filtr, i) in (definicja.Filtry ?? []).Select((f, i) => (f, i)))
        {
            if (!filtr.Pytaj || pola.FirstOrDefault(p => p.Key == filtr.Pole) is not { } pole)
            {
                continue;
            }

            var etykieta = Etykieta(filtr.Etykieta) ?? $"{pole.Label} — {translator.T($"raport.operator.{filtr.Operator}")}";
            wynik.Add(Parametr(Nazwa(i), etykieta, pole, filtr.Wartosci?.ElementAtOrDefault(0)));
            if (filtr.Operator == OperatoryFiltra.Miedzy)
            {
                wynik.Add(Parametr(Nazwa(i) + "_do", $"{etykieta} ({translator.T("raport.parametr.do")})", pole, filtr.Wartosci?.ElementAtOrDefault(1)));
            }
        }

        return wynik;
    }

    /// <summary>Uprawnienia wymagane przez pola użyte w kolumnach i filtrach.</summary>
    public static IEnumerable<string> WymaganePola(DefinicjaRaportu definicja, IReadOnlyList<ReportSourceField> pola)
    {
        ArgumentNullException.ThrowIfNull(definicja);
        var klucze = (definicja.Kolumny ?? []).Select(k => k?.Pole).Concat((definicja.Filtry ?? []).Select(f => f?.Pole)).ToHashSet(StringComparer.Ordinal);
        return pola.Where(p => klucze.Contains(p.Key)).Select(p => p.RequiredPermission).OfType<string>().Distinct(StringComparer.Ordinal);
    }

    /// <summary>Kompletna walidacja definicji: nazwy z rejestrów, zgodność typów, waluty kwot i uprawnienia użytkownika do źródła oraz pól.</summary>
    public async Task<Result> SprawdzAsync(DefinicjaRaportu definicja, Func<string, bool> maUprawnienie, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definicja);
        ArgumentNullException.ThrowIfNull(maUprawnienie);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Blad(string sciezka, string klucz, params object?[] args) => bledy.TryAdd(sciezka, [translator.T($"raport.definicja.{klucz}", args)]);

        // Źródło bez uprawnienia wygląda tak samo jak nieistniejące.
        if (sources.Find(definicja.Zrodlo) is not { } zrodlo || !maUprawnienie(zrodlo.RequiredPermission))
        {
            Blad("zrodlo", "zrodlo");
            return Niepoprawna(bledy);
        }

        var pola = (await PolaAsync(zrodlo, ct).ConfigureAwait(false)).ToDictionary(p => p.Key, StringComparer.Ordinal);
        var kolumny = definicja.Kolumny ?? [];
        var uzyte = new List<ReportSourceField>();
        if (kolumny.Count is 0 or > MaksKolumn)
        {
            Blad("kolumny", "liczba_kolumn", MaksKolumn);
            return Niepoprawna(bledy);
        }

        for (var i = 0; i < kolumny.Count; i++)
        {
            var (k, sciezka) = (kolumny[i], $"kolumny[{i}]");
            if (k?.Pole is null || !pola.TryGetValue(k.Pole, out var pole))
            {
                Blad(sciezka, "pole", k?.Pole);
                continue;
            }

            uzyte.Add(pole);
            if (k.Funkcja is not null && (k.Przedzial is not null || !FunkcjeRaportu.Dla(pole).Contains(k.Funkcja)))
            {
                Blad(sciezka, "funkcja", pole.Label);
            }
            else if (k.Przedzial is not null && (pole.Type != ReportColumnType.Date || !PrzedzialyRaportu.Wszystkie.Contains(k.Przedzial)))
            {
                Blad(sciezka, "przedzial", pole.Label);
            }
            else if (kolumny.Take(i).Any(x => x?.Pole == k.Pole && x.Funkcja == k.Funkcja && x.Przedzial == k.Przedzial))
            {
                Blad(sciezka, "powtorzona", pole.Label);
            }
            else if (pole.CurrencyField is { } waluta && k.Funkcja != FunkcjeRaportu.Liczba && !kolumny.Any(x => x?.Pole == waluta && x.Funkcja is null))
            {
                Blad(sciezka, "waluta", pole.Label, pola.GetValueOrDefault(waluta)?.Label);
            }

            SprawdzEtykiete(k.Etykieta, sciezka, Blad);
        }

        if (definicja.Filtry is { Count: > MaksFiltrow })
        {
            Blad("filtry", "liczba_filtrow", MaksFiltrow);
        }

        foreach (var (f, i) in (definicja.Filtry ?? []).Take(MaksFiltrow).Select((f, i) => (f, i)))
        {
            var sciezka = $"filtry[{i}]";
            if (f?.Pole is null || !pola.TryGetValue(f.Pole, out var pole))
            {
                Blad(sciezka, "pole", f?.Pole);
                continue;
            }

            uzyte.Add(pole);
            var wartosci = f.Wartosci ?? [];
            if (OperatoryFiltra.Dla(pole.Type).FirstOrDefault(o => o.Kod == f.Operator) is not { } op)
            {
                Blad(sciezka, "operator", pole.Label);
            }
            else if (f.Pytaj && !op.MoznaPytac)
            {
                Blad(sciezka, "pytaj", pole.Label);
            }
            else if (pole.Sensitive && wartosci.Any(w => !string.IsNullOrEmpty(w)))
            {
                Blad(sciezka, "wrazliwe", pole.Label);
            }
            else if (wartosci.Count > op.MaksWartosci || (!f.Pytaj && wartosci.Count < op.MinWartosci) || wartosci.Any(w => !(f.Pytaj && string.IsNullOrEmpty(w)) && Wartosc(pole, w) is null))
            {
                Blad(sciezka, "wartosc", pole.Label);
            }

            SprawdzEtykiete(f.Etykieta, sciezka, Blad);
        }

        if (definicja.Sortowanie is { } s && (s.Count > MaksSortowan || s.Any(x => x is null || x.Kolumna < 0 || x.Kolumna >= kolumny.Count)))
        {
            Blad("sortowanie", "sortowanie", MaksSortowan);
        }

        if (definicja.Okres is not null && !OkresyRaportu.Wszystkie.Contains(definicja.Okres))
        {
            Blad("okres", "okres");
        }

        if (bledy.Count > 0)
        {
            return Niepoprawna(bledy);
        }

        var niedostepne = uzyte.Where(p => p.RequiredPermission is { } u && !maUprawnienie(u)).Select(p => p.Label).Distinct(StringComparer.Ordinal).ToList();
        return niedostepne.Count == 0
            ? Result.Success()
            : Error.Forbidden("raporty.pole_niedostepne", $"Raport używa pól, do których nie masz uprawnień: {string.Join(", ", niedostepne)}.")
                .WithArgs(("pola", string.Join(", ", niedostepne)));
    }

    public async Task<Result<ReportResult>> WykonajAsync(
        DefinicjaRaportu definicja, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definicja);
        ArgumentNullException.ThrowIfNull(parametry);
        ArgumentNullException.ThrowIfNull(context);
        var poprawna = await SprawdzAsync(definicja, context.HasPermission, ct).ConfigureAwait(false);
        if (poprawna.IsFailure)
        {
            return poprawna.Error;
        }

        var zrodlo = sources.Find(definicja.Zrodlo)!;
        var pola = (await PolaAsync(zrodlo, ct).ConfigureAwait(false)).ToDictionary(p => p.Key, StringComparer.Ordinal);
        DateOnly? od = null, @do = null;
        if (zrodlo.PeriodField is not null)
        {
            (od, @do) = (parametry.Date("od"), parametry.Date("do"));
            if (Definicje.OkresRaportu.Sprawdz(parametry, translator) is { } blad)
            {
                return blad;
            }
        }

        var filtry = Filtry(definicja, pola, parametry);
        var klucze = definicja.Kolumny.Select(k => k.Pole).Concat(filtry.Select(f => f.Pole.Key))
            .Concat(definicja.Kolumny.Select(k => pola[k.Pole].CurrencyField).OfType<string>()).Distinct(StringComparer.Ordinal).ToList();
        var limit = options.Value.MaksRekordowZrodla;
        var dane = await zrodlo.RowsAsync(new ReportSourceQuery(od, @do, klucze, limit), ct).ConfigureAwait(false);
        if (dane.Count > limit)
        {
            return RaportySupport.ZaDuzoDanych;
        }

        var indeksy = filtry.Select(f => klucze.IndexOf(f.Pole.Key)).ToArray();
        IReadOnlyList<IReadOnlyList<object?>> wiersze = filtry.Count == 0 ? dane : [.. dane.Where(w => filtry.Select((f, i) => f.Operator.Spelnia(w[indeksy[i]], f.Wartosci)).All(x => x))];
        var kolumny = definicja.Kolumny.Select(k => new Kolumna(k, pola[k.Pole], KolumnaWyniku(k, pola[k.Pole]), klucze.IndexOf(k.Pole))).ToList();
        var zGrupami = kolumny.Any(k => k.Definicja.Funkcja is not null);
        List<IReadOnlyList<object?>> wynik = zGrupami
            ? [.. wiersze.GroupBy(w => new Klucz([.. kolumny.Where(k => k.Definicja.Funkcja is null).Select(k => Komorka(k, w))])).Select(g => (IReadOnlyList<object?>)Grupa(kolumny, g))]
            : [.. wiersze.Select(w => (IReadOnlyList<object?>)[.. kolumny.Select(k => Komorka(k, w))])];

        Sortuj(wynik, definicja.Sortowanie is { Count: > 0 } s ? s : zGrupami ? [.. kolumny.Select((k, i) => (k, i)).Where(x => x.k.Definicja.Funkcja is null).Select(x => new SortowanieRaportu(x.i))] : []);
        return new ReportResult(
            [.. kolumny.Select(k => k.Wynik)], wynik,
            Totals: definicja.Podsumowanie && wiersze.Count > 0 ? Suma(kolumny, wiersze, klucze) : null,
            Chart: definicja.Wykres ? Wykres(kolumny) : null);
    }

    private static string Nazwa(int filtr) => FormattableString.Invariant($"filtr{filtr + 1}");

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ReportParameterDefinition Parametr(string nazwa, string etykieta, ReportSourceField pole, string? domyslna)
    {
        var typ = pole.Type switch
        {
            ReportColumnType.Text => pole.Options is null ? ReportParameterType.Text : ReportParameterType.Choice,
            ReportColumnType.Bool => ReportParameterType.Bool,
            ReportColumnType.Date => ReportParameterType.Date,
            _ => ReportParameterType.Number,
        };
        return new ReportParameterDefinition(nazwa, etykieta, typ, Default: domyslna, Options: pole.Options);
    }

    private Error Niepoprawna(Dictionary<string, string[]> bledy) => Error.Validation("raporty.definicja", translator.T("raporty.definicja"), bledy);

    private static void SprawdzEtykiete(IReadOnlyDictionary<string, string>? etykieta, string sciezka, Action<string, string, object?[]> blad)
    {
        if (etykieta is not null && !PoprawnyTekst(etykieta, MaksDlugoscEtykiety))
        {
            blad(sciezka, "etykieta", [MaksDlugoscEtykiety]);
        }
    }

    /// <summary>Tekst wielojęzyczny: znane kody języków, limit długości, bez znaków sterujących i znaczników.</summary>
    internal static bool PoprawnyTekst(IReadOnlyDictionary<string, string> tekst, int maks) =>
        tekst.Count <= 20 && tekst.All(p => Domain.Tlumaczenia.ReguliTlumaczen.PoprawnyKodJezyka(p.Key)
            && (p.Value is null || (p.Value.Length <= maks && !p.Value.Any(char.IsControl) && !p.Value.AsSpan().ContainsAny('<', '>'))));

    private string? Etykieta(IReadOnlyDictionary<string, string>? etykieta) =>
        etykieta is null ? null : translator.Label(LocalizedText.Of(etykieta)) is { Length: > 0 } tekst ? tekst : etykieta.Values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static object? Wartosc(ReportSourceField pole, string? tekst)
    {
        if (string.IsNullOrEmpty(tekst) || tekst.Length > MaksDlugoscWartosci)
        {
            return null;
        }

        return pole.Type switch
        {
            ReportColumnType.Text => pole.Options is null || pole.Options.Any(o => o.Value == tekst) ? tekst : null,
            ReportColumnType.Bool => bool.TryParse(tekst, out var b) ? b : null,
            ReportColumnType.Date => DateOnly.TryParseExact(tekst, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
            _ => decimal.TryParse(tekst, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var l) ? l : null,
        };
    }

    private sealed record Filtr(ReportSourceField Pole, OperatorFiltra Operator, IReadOnlyList<object> Wartosci);

    private static List<Filtr> Filtry(DefinicjaRaportu definicja, Dictionary<string, ReportSourceField> pola, ReportParameterValues parametry)
    {
        var wynik = new List<Filtr>();
        foreach (var (f, i) in (definicja.Filtry ?? []).Select((f, i) => (f, i)))
        {
            var pole = pola[f.Pole];
            var op = OperatoryFiltra.Dla(pole.Type).First(o => o.Kod == f.Operator);
            if (!f.Pytaj)
            {
                wynik.Add(new Filtr(pole, op, [.. (f.Wartosci ?? []).Select(w => Wartosc(pole, w)!)]));
                continue;
            }

            var (od, @do) = (parametry.Value(Nazwa(i)), parametry.Value(Nazwa(i) + "_do"));
            if (op.Kod != OperatoryFiltra.Miedzy)
            {
                if (od is not null)
                {
                    wynik.Add(new Filtr(pole, op, [od]));
                }

                continue;
            }

            // Przedział z jedną pustą granicą działa jako „od” albo „do”.
            var operatory = OperatoryFiltra.Dla(pole.Type);
            if (od is not null)
            {
                wynik.Add(new Filtr(pole, operatory.First(o => o.Kod == "nie_mniejsze"), [od]));
            }

            if (@do is not null)
            {
                wynik.Add(new Filtr(pole, operatory.First(o => o.Kod == "nie_wieksze"), [@do]));
            }
        }

        return wynik;
    }

    private ReportColumn KolumnaWyniku(KolumnaRaportu k, ReportSourceField pole)
    {
        var dodatek = k.Funkcja ?? k.Przedzial;
        var etykieta = Etykieta(k.Etykieta) ?? (dodatek is null || k.Funkcja == FunkcjeRaportu.Suma ? pole.Label
            : k.Funkcja is not null ? $"{pole.Label} ({translator.T($"raport.funkcja.{k.Funkcja}")})"
            : translator.T($"raport.przedzial.{k.Przedzial}"));
        var typ = k.Funkcja == FunkcjeRaportu.Liczba ? ReportColumnType.Whole : k.Przedzial is not null ? ReportColumnType.Text : pole.Type;
        return new ReportColumn(dodatek is null ? k.Pole : $"{k.Pole}.{dodatek}", etykieta, typ);
    }

    private static object? Komorka(Kolumna k, IReadOnlyList<object?> wiersz)
    {
        var w = wiersz[k.Indeks];
        return w switch
        {
            DateOnly d when k.Definicja.Przedzial is { } p => PrzedzialyRaportu.Etykieta(p, d),
            string s when k.Pole.Options is { } opcje => opcje.FirstOrDefault(o => o.Value == s)?.Label ?? s,
            _ => w,
        };
    }

    private static object?[] Grupa(List<Kolumna> kolumny, IGrouping<Klucz, IReadOnlyList<object?>> grupa)
    {
        var wiersze = grupa.ToList();
        var nr = 0;
        return [.. kolumny.Select(k => k.Definicja.Funkcja is { } f ? Funkcja(f, k, wiersze) : grupa.Key.Wartosci[nr++])];
    }

    private static object? Funkcja(string funkcja, Kolumna k, IReadOnlyList<IReadOnlyList<object?>> wiersze)
    {
        var wartosci = wiersze.Select(w => OperatoryFiltra.Normalizuj(w[k.Indeks])).ToList();
        if (funkcja == FunkcjeRaportu.Liczba)
        {
            return wartosci.Count(w => w is not (null or ""));
        }

        if (k.Pole.EmptyMeansUnknown && wartosci.Contains(null))
        {
            return null;
        }

        var pelne = wartosci.OfType<object>().ToList();
        object? wynik = (funkcja, pelne.Count) switch
        {
            (FunkcjeRaportu.Suma, _) => pelne.Cast<decimal>().Sum(),
            (_, 0) => null,
            (FunkcjeRaportu.Minimum, _) => pelne.Min(),
            (FunkcjeRaportu.Maksimum, _) => pelne.Max(),
            _ => decimal.Round(pelne.Cast<decimal>().Average(), k.Pole.Type == ReportColumnType.Money ? 2 : 4, MidpointRounding.AwayFromZero),
        };
        return wynik;
    }

    private static object?[] Suma(List<Kolumna> kolumny, IReadOnlyList<IReadOnlyList<object?>> wiersze, List<string> klucze) =>
    [
        .. kolumny.Select(k =>
        {
            var funkcja = k.Definicja.Funkcja ?? (k.Pole.Summable && k.Definicja.Przedzial is null ? FunkcjeRaportu.Suma : null);
            if (funkcja is null)
            {
                return null;
            }

            var mieszane = funkcja != FunkcjeRaportu.Liczba && k.Pole.CurrencyField is { } w && wiersze.Select(x => x[klucze.IndexOf(w)]).Distinct().Skip(1).Any();
            return mieszane ? null : Funkcja(funkcja, k, wiersze);
        }),
    ];

    /// <summary>Serie to kolumny z funkcją tego samego typu co pierwsza (jedna oś wartości); oś opisują kolumny grupujące.</summary>
    private static ReportChart? Wykres(List<Kolumna> kolumny)
    {
        var serie = kolumny.Where(k => k.Definicja.Funkcja is not null && k.Wynik.Type is ReportColumnType.Money or ReportColumnType.Number or ReportColumnType.Whole).ToList();
        var osie = kolumny.Where(k => k.Definicja.Funkcja is null).Select(k => k.Wynik.Key).ToList();
        return serie.Count == 0 || osie.Count == 0 ? null : new ReportChart(osie, [.. serie.Where(s => s.Wynik.Type == serie[0].Wynik.Type).Select(s => s.Wynik.Key)]);
    }

    private void Sortuj(List<IReadOnlyList<object?>> wiersze, IReadOnlyList<SortowanieRaportu> sortowanie)
    {
        if (sortowanie.Count == 0)
        {
            return;
        }

        var teksty = translator.Culture.CompareInfo;
        IOrderedEnumerable<IReadOnlyList<object?>>? wynik = null;
        foreach (var s in sortowanie)
        {
            // Puste zawsze na końcu, niezależnie od kierunku.
            var porownanie = Comparer<object?>.Create((a, b) => (OperatoryFiltra.Normalizuj(a), OperatoryFiltra.Normalizuj(b)) switch
            {
                (null, null) => 0,
                (null, _) => 1,
                (_, null) => -1,
                (string x, string y) => teksty.Compare(x, y, CompareOptions.IgnoreCase) * (s.Malejaco ? -1 : 1),
                (IComparable x, { } y) => x.CompareTo(y) * (s.Malejaco ? -1 : 1),
                _ => 0,
            });
            wynik = wynik is null ? wiersze.OrderBy(w => w[s.Kolumna], porownanie) : wynik.ThenBy(w => w[s.Kolumna], porownanie);
        }

        var lista = wynik!.ToList();
        wiersze.Clear();
        wiersze.AddRange(lista);
    }

    /// <summary>Klucz grupy: równość po wartościach.</summary>
    private sealed class Klucz(object?[] wartosci) : IEquatable<Klucz>
    {
        public object?[] Wartosci => wartosci;

        public bool Equals(Klucz? other) => other is not null && wartosci.SequenceEqual(other.Wartosci);

        public override bool Equals(object? obj) => Equals(obj as Klucz);

        public override int GetHashCode()
        {
            var hash = default(HashCode);
            foreach (var w in wartosci)
            {
                hash.Add(w);
            }

            return hash.ToHashCode();
        }
    }
}
