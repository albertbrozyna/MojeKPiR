using System.Globalization;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.Wymiana.Encje;

/// <summary>
/// Karty środków trwałych i WNiP w wymianie danych (etap 10a-4, ADR-114): tożsamością jest numer inwentarzowy, a zapis idzie przez te same handlery co API.
/// Eksport podaje dotychczasowe odpisy jako stan otwarcia, więc plik można wczytać do innej firmy i kontynuować amortyzację.
/// </summary>
internal sealed class SrodkiTrwaleExchangeEntity(
    ISrodekTrwalyRepository srodki, IRuleSetResolver reguly, IKlasyfikacjaKst kst, ICustomFieldsService poleWlasne, ICustomFieldsAccessor accessor, ITranslator translator, ITenantContext tenant,
    IIdGenerator ids, TimeProvider time, IUlgaFirmyRepository ulgi) : IExchangeEntity
{
    private const string Liczba = "wymiana.st.liczba";
    private static readonly string[] WymaganePrzyDodaniu = ["dataNabycia", "wartoscPoczatkowa"];

    public string Code => "srodki-trwale";

    public string Name => translator.T("wymiana.st.nazwa");

    public string ReadPermission => "srodki-trwale.odczyt";

    public string WritePermission => "srodki-trwale.edycja";

    public IReadOnlyList<ExchangeFilter> Filters => [new("zbyte", translator.T("wymiana.st.filtr_zbyte"), ExchangeFieldType.Bool)];

    private ExchangeField Pole(string klucz, string etykieta, ExchangeFieldType typ, bool wymagane = false, IReadOnlyList<string>? aliasy = null, IReadOnlyList<string>? opcje = null, string? podpowiedz = null) =>
        new(klucz, translator.T($"st.pole.{etykieta}"), typ, wymagane, klucz == "numerInwentarzowy", aliasy, opcje, Hint: podpowiedz is null ? null : translator.T($"wymiana.st.podpowiedz.{podpowiedz}"));

    public async Task<IReadOnlyList<ExchangeField>> FieldsAsync(CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(SrodekTrwalyPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var metody = await MetodyAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            Pole("numerInwentarzowy", "numer_inwentarzowy", ExchangeFieldType.Text, true, ["numer", "nr inwentarzowy", "inventory number"]),
            Pole("nazwa", "nazwa", ExchangeFieldType.Text, true, ["nazwa srodka", "okreslenie srodka trwalego", "name"]),
            Pole("rodzaj", "rodzaj", ExchangeFieldType.Choice, opcje: Enum.GetNames<RodzajSrodkaTrwalego>(), podpowiedz: "rodzaj"),
            Pole("symbolKst", "symbol_kst", ExchangeFieldType.Text, aliasy: ["kst", "symbol", "symbol kst"]),
            Pole("dataNabycia", "data_nabycia", ExchangeFieldType.Date, true, ["data zakupu", "purchase date"]),
            Pole("dataPrzyjecia", "data_przyjecia", ExchangeFieldType.Date, aliasy: ["data przyjecia do uzywania"], podpowiedz: "data_przyjecia"),
            Pole("dataWprowadzenia", "data_wprowadzenia", ExchangeFieldType.Date, aliasy: ["data wprowadzenia do ewidencji"], podpowiedz: "data_wprowadzenia"),
            Pole("wartoscPoczatkowa", "wartosc_poczatkowa", ExchangeFieldType.Number, true, ["wartosc", "initial value"], podpowiedz: "wartosc_poczatkowa"),
            Pole("dowodNabycia", "dowod_nabycia", ExchangeFieldType.Text, aliasy: ["numer faktury", "dowod", "dokument"]),
            Pole("sposobNabycia", "sposob_nabycia", ExchangeFieldType.Choice, opcje: Enum.GetNames<SposobNabyciaSrodka>()),
            Pole("metoda", "metoda", ExchangeFieldType.Choice, true, ["metoda amortyzacji", "method"], metody),
            Pole("wariant", "wariant", ExchangeFieldType.Text),
            Pole("stawkaWykazuProc", "stawka_wykazu", ExchangeFieldType.Number, aliasy: ["stawka", "stawka amortyzacji", "stawka amortyzacyjna", "rate"]),
            Pole("wspolczynnik", "wspolczynnik", ExchangeFieldType.Number),
            Pole("stawkaProc", "stawka_indywidualna", ExchangeFieldType.Number),
            Pole("okresOdpisow", "okres_odpisow", ExchangeFieldType.Choice, opcje: Enum.GetNames<OkresOdpisow>()),
            Pole("miesiacOdpisuJednorazowego", "miesiac_odpisu_jednorazowego", ExchangeFieldType.Date),
            Pole("oswiadczenia", "oswiadczenia", ExchangeFieldType.Text, podpowiedz: "oswiadczenia"),
            Pole("otwarcieDo", "otwarcie_do", ExchangeFieldType.Date, aliasy: ["ostatni miesiac odpisow", "umorzenie na dzien"], podpowiedz: "otwarcie_do"),
            Pole("otwarcieUmorzenie", "otwarcie_umorzenie", ExchangeFieldType.Number, aliasy: ["umorzenie", "dotychczasowe umorzenie", "suma odpisow", "accumulated depreciation"]),
            Pole("otwarcieWTymRoku", "otwarcie_w_tym_roku", ExchangeFieldType.Number, aliasy: ["odpisy w roku"]),
            Pole("otwarcieKoszt", "otwarcie_koszt", ExchangeFieldType.Number),
            Pole("uwagi", "uwagi", ExchangeFieldType.Text, aliasy: ["notatki", "opis", "notes"]),
            .. PolaWlasneWymiany.Kolumny(poleWlasne.Loaded(SrodekTrwalyPolaWlasne.EntityType)),
        ];
    }

    private async Task<IReadOnlyList<string>> MetodyAsync(CancellationToken ct)
    {
        var slowniki = await SrodkiTrwaleSupport.SlownikiAsync(reguly, SrodkiTrwaleSupport.Dzis(time), ct).ConfigureAwait(false);
        return slowniki.IsSuccess ? [.. slowniki.Value.Metody.Select(m => m.Kod)] : [];
    }

    // ---------- Import ----------

    /// <summary>Wiersz jako dane karty; puste komórki zostawiają wartość istniejącej karty.</summary>
    private async Task<(DaneSrodkaTrwalegoDto Dane, List<ExchangeIssue> Problemy)> CzytajAsync(
        IReadOnlyDictionary<string, string?> v, ExchangeRowContext ctx, SrodekTrwaly? karta, CancellationToken ct)
    {
        var problemy = new List<ExchangeIssue>();
        string? T(string klucz) => v.TryGetValue(klucz, out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
        void Zle(string klucz, string komunikat) => problemy.Add(new(klucz, "wymiana.wartosc", translator.T(komunikat, T(klucz) ?? string.Empty)));

        decimal? Kwota(string klucz, decimal? domyslna)
        {
            if (T(klucz) is not { } t)
            {
                return domyslna;
            }

            if (ExchangeValues.ParseDecimal(t.TrimEnd('%'), ctx.Options) is { } d)
            {
                return d;
            }

            Zle(klucz, Liczba);
            return domyslna;
        }

        DateOnly? Data(string klucz, DateOnly? domyslna)
        {
            if (T(klucz) is not { } t)
            {
                return domyslna;
            }

            if (ExchangeValues.ParseDate(t, ctx.Options) is { } d || DateOnly.TryParseExact(t, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
            {
                return d;
            }

            Zle(klucz, "wymiana.st.data");
            return domyslna;
        }

        TEnum? Wybor<TEnum>(string klucz, TEnum? domyslna)
            where TEnum : struct, Enum
        {
            if (T(klucz) is not { } t)
            {
                return domyslna;
            }

            var n = WymianaSupport.NormalizeHeader(t);
            foreach (var w in Enum.GetValues<TEnum>())
            {
                if (WymianaSupport.NormalizeHeader(w.ToString()) == n)
                {
                    return w;
                }
            }

            Zle(klucz, "wymiana.st.wybor");
            return domyslna;
        }

        var metoda = T("metoda") ?? karta?.Metoda;
        if (T("metoda") is { } podana)
        {
            var n = WymianaSupport.NormalizeHeader(podana);
            metoda = (await MetodyAsync(ct).ConfigureAwait(false)).FirstOrDefault(m => WymianaSupport.NormalizeHeader(m) == n || WymianaSupport.NormalizeHeader(translator.T($"st.metoda.{m}")) == n);
            if (metoda is null)
            {
                Zle("metoda", "wymiana.st.wybor");
            }
        }

        foreach (var klucz in WymaganePrzyDodaniu.Where(k => karta is null && T(k) is null))
        {
            problemy.Add(new(klucz, "wymiana.wymagane", translator.T("wymiana.st.wymagane")));
        }

        var nabycie = Data("dataNabycia", karta?.DataNabycia) ?? default;
        var przyjecie = Data("dataPrzyjecia", karta?.DataPrzyjecia) ?? nabycie;
        var otwarcie = karta?.Otwarcie;
        var wlasne = PolaWlasneWymiany.Czytaj(poleWlasne.Loaded(SrodekTrwalyPolaWlasne.EntityType), v, ctx.Options, problemy);
        var dane = new DaneSrodkaTrwalegoDto(
            Wybor<RodzajSrodkaTrwalego>("rodzaj", karta?.Rodzaj) ?? RodzajSrodkaTrwalego.SrodekTrwaly, T("numerInwentarzowy") ?? karta?.NumerInwentarzowy, T("nazwa") ?? karta?.Nazwa,
            T("symbolKst") ?? karta?.SymbolKst, nabycie, przyjecie, Data("dataWprowadzenia", karta?.DataWprowadzenia) ?? przyjecie, Kwota("wartoscPoczatkowa", karta?.WartoscPoczatkowa) ?? 0m,
            T("dowodNabycia") ?? karta?.DowodNabycia, metoda, T("wariant") ?? karta?.Wariant, Kwota("stawkaWykazuProc", karta is { StawkaWykazuProc: > 0m } ? karta.StawkaWykazuProc : null),
            Kwota("wspolczynnik", karta?.Wspolczynnik), Kwota("stawkaProc", karta?.StawkaProc), Wybor<OkresOdpisow>("okresOdpisow", karta?.OkresOdpisow) ?? OkresOdpisow.Miesieczny,
            Data("miesiacOdpisuJednorazowego", karta is { Algorytm: AlgorytmAmortyzacji.Jednorazowy } ? karta.PierwszyOdpis : null),
            T("oswiadczenia")?.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? karta?.Oswiadczenia, T("uwagi") ?? karta?.Uwagi,
            wlasne.Count == 0 ? null : wlasne, Wybor<SposobNabyciaSrodka>("sposobNabycia", karta?.SposobNabycia), Data("otwarcieDo", karta?.OtwarcieDo), Kwota("otwarcieUmorzenie", otwarcie?.Umorzenie),
            Kwota("otwarcieWTymRoku", otwarcie?.WTymRoku), Kwota("otwarcieKoszt", otwarcie?.Koszt));
        return (dane, problemy);
    }

    private async Task<SrodekTrwaly?> IstniejacaAsync(IReadOnlyDictionary<string, string?> v, CancellationToken ct) =>
        v.TryGetValue("numerInwentarzowy", out var numer) && !string.IsNullOrWhiteSpace(numer) ? await srodki.PoNumerzeAsync(numer.Trim(), ct).ConfigureAwait(false) : null;

    public async Task<ExchangeRowCheck> CheckAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        await poleWlasne.PreloadAsync(SrodekTrwalyPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var karta = await IstniejacaAsync(values, cancellationToken).ConfigureAwait(false);
        if (karta is not null && context.Mode == ExchangeImportMode.Skip)
        {
            return new ExchangeRowCheck(ExchangeRowAction.Skip, karta.NumerInwentarzowy, []);
        }

        var (dane, problemy) = await CzytajAsync(values, context, karta, cancellationToken).ConfigureAwait(false);
        if (problemy.Count == 0)
        {
            problemy.AddRange(await SprawdzAsync(dane, karta, cancellationToken).ConfigureAwait(false));
        }

        return new ExchangeRowCheck(
            problemy.Count > 0 ? ExchangeRowAction.Error : karta is null ? ExchangeRowAction.Create : ExchangeRowAction.Update, dane.NumerInwentarzowy, problemy);
    }

    /// <summary>Te same reguły co przy zapisie, na karcie próbnej, która nie trafia do repozytorium.</summary>
    private async Task<IEnumerable<ExchangeIssue>> SprawdzAsync(DaneSrodkaTrwalegoDto dane, SrodekTrwaly? karta, CancellationToken ct)
    {
        IEnumerable<ExchangeIssue> Problemy(Error e) => e.Details is { Count: > 0 } d
            ? d.SelectMany(p => p.Value.Select(m => new ExchangeIssue(p.Key, e.Code, m)))
            : [new ExchangeIssue(null, e.Code, translator.Translate(e))];

        var forma = await new DaneSrodkaTrwalegoDtoValidator().ValidateAsync(dane, ct).ConfigureAwait(false);
        if (!forma.IsValid)
        {
            return forma.Errors.Select(b => new ExchangeIssue(char.ToLowerInvariant(b.PropertyName[0]) + b.PropertyName[1..], b.ErrorCode, b.ErrorMessage));
        }

        if (karta is not null && (karta.Zbyty || karta.Odpisy.Count > 0 || karta.Zmiany.Count > 0))
        {
            return [new ExchangeIssue(null, "st.po_pierwszym_odpisie", translator.T("st.po_pierwszym_odpisie"))];
        }

        if (SrodkiTrwaleSupport.WPrzyszlosci(dane, time))
        {
            return Problemy(SrodkiTrwaleSupport.OtwarcieWPrzyszlosci);
        }

        var kontekst = await SrodkiTrwaleSupport.KontekstAsync(reguly, kst, srodki, dane, karta?.Id, ct).ConfigureAwait(false);
        if (kontekst.IsFailure)
        {
            return Problemy(kontekst.Error);
        }

        var proba = SrodekTrwaly.Przyjmij(new SrodekTrwalyId(ids.NewId()), tenant.Current!.Value, dane.DoDomeny(), kontekst.Value, time.GetUtcNow());
        if (proba.IsFailure)
        {
            return Problemy(proba.Error);
        }

        if (karta is not null)
        {
            accessor.Set(proba.Value, accessor.Get(karta));
        }

        var pola = await poleWlasne.ApplyAsync(SrodekTrwalyPolaWlasne.EntityType, proba.Value, proba.Value.Id.Value, dane.PolaWlasne, karta is null, ct).ConfigureAwait(false);
        return pola.IsFailure ? Problemy(pola.Error) : [];
    }

    public async Task<Result<ExchangeRowAction>> ApplyAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        await poleWlasne.PreloadAsync(SrodekTrwalyPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var karta = await IstniejacaAsync(values, cancellationToken).ConfigureAwait(false);
        if (karta is not null && context.Mode == ExchangeImportMode.Skip)
        {
            return ExchangeRowAction.Skip;
        }

        var (dane, problemy) = await CzytajAsync(values, context, karta, cancellationToken).ConfigureAwait(false);
        if (problemy.Count > 0)
        {
            return Error.Validation(problemy[0].Code, problemy[0].Message);
        }

        if (karta is null)
        {
            var nowa = await new PrzyjmijSrodekTrwalyHandler(srodki, reguly, kst, translator, tenant, ids, time, poleWlasne, ulgi).Handle(new PrzyjmijSrodekTrwaly(dane), cancellationToken).ConfigureAwait(false);
            return nowa.IsFailure ? nowa.Error : ExchangeRowAction.Create;
        }

        var zmieniona = await new ZmienSrodekTrwalyHandler(srodki, reguly, kst, translator, poleWlasne, time).Handle(new ZmienSrodekTrwaly(karta.Id.Value, dane), cancellationToken).ConfigureAwait(false);
        return zmieniona.IsFailure ? zmieniona.Error : ExchangeRowAction.Update;
    }

    // ---------- Eksport ----------

    public async Task<Result<ExchangeExportData>> ExportAsync(ExchangeExportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var pola = await FieldsAsync(cancellationToken).ConfigureAwait(false);
        if (request.Columns is { Count: > 0 } wybrane)
        {
            var nieznane = wybrane.Where(c => pola.All(f => f.Key != c)).ToList();
            if (nieznane.Count > 0)
            {
                return Error.Validation("wymiana.eksport.kolumny", $"Nieznane kolumny: {string.Join(", ", nieznane)}.");
            }

            pola = [.. pola.Where(f => wybrane.Contains(f.Key))];
        }

        var zbyte = request.Filters.TryGetValue("zbyte", out var filtr) && ExchangeValues.ParseBool(filtr) == true;
        var karty = (await srodki.ListAsync(null, cancellationToken).ConfigureAwait(false)).Where(s => zbyte || !s.Zbyty).ToList();
        var wiersze = new List<IReadOnlyList<object?>>();
        foreach (var s in karty.Take(request.MaxRows))
        {
            var pw = await poleWlasne.ReadAsync(SrodekTrwalyPolaWlasne.EntityType, s, s.Id.Value, false, cancellationToken).ConfigureAwait(false);
            var wartosci = Wartosci(s);
            wiersze.Add([.. pola.Select(p => p.Custom ? PolaWlasneWymiany.Wartosc(pw, p) : wartosci.GetValueOrDefault(p.Key))]);
        }

        return new ExchangeExportData(Code, Name, pola, wiersze, time.GetUtcNow(), karty.Count > request.MaxRows);
    }

    private static Dictionary<string, object?> Wartosci(SrodekTrwaly s)
    {
        var ostatni = s.Odpisy.Select(o => o.Okres).Concat(s.Otwarcie is { } o ? [o.Do] : []).OrderDescending().Cast<MiesiacAmortyzacji?>().FirstOrDefault();
        return new(StringComparer.Ordinal)
        {
            ["numerInwentarzowy"] = s.NumerInwentarzowy,
            ["nazwa"] = s.Nazwa,
            ["rodzaj"] = s.Rodzaj.ToString(),
            ["symbolKst"] = s.SymbolKst,
            ["dataNabycia"] = s.DataNabycia,
            ["dataPrzyjecia"] = s.DataPrzyjecia,
            ["dataWprowadzenia"] = s.DataWprowadzenia,
            ["wartoscPoczatkowa"] = s.Wartosc,
            ["dowodNabycia"] = s.DowodNabycia,
            ["sposobNabycia"] = s.SposobNabycia?.ToString(),
            ["metoda"] = s.Metoda,
            ["wariant"] = s.Wariant,
            ["stawkaWykazuProc"] = s.Algorytm != AlgorytmAmortyzacji.Jednorazowy && s.Wariant is null ? s.StawkaWykazuProc : null,
            ["wspolczynnik"] = s.Wspolczynnik,
            ["stawkaProc"] = s.Wariant is null ? null : s.StawkaProc,
            ["okresOdpisow"] = s.OkresOdpisow.ToString(),
            ["miesiacOdpisuJednorazowego"] = s.Algorytm == AlgorytmAmortyzacji.Jednorazowy ? s.PierwszyOdpis : null,
            ["oswiadczenia"] = s.Oswiadczenia.Count > 0 ? string.Join('|', s.Oswiadczenia) : null,
            ["otwarcieDo"] = ostatni is { } m ? new DateOnly(m.Rok, m.Miesiac, 1) : null,
            ["otwarcieUmorzenie"] = ostatni is null ? null : s.Umorzenie,
            ["otwarcieWTymRoku"] = ostatni is { } r ? s.OdpisyRoku(r.Rok, r).Kwota : null,
            ["otwarcieKoszt"] = ostatni is null ? null : s.OtwarcieKoszt + s.Odpisy.Sum(x => x.KosztPodatkowy),
            ["uwagi"] = s.Uwagi,
        };
    }
}
