using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Katalog;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Katalog;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana.Encje;

/// <summary>Towary i usługi w wymianie danych (etap 13c-2): tożsamością jest kod (SKU), a zapis idzie przez te same handlery co API.</summary>
internal sealed class KatalogExchangeEntity(
    IPozycjaKatalogRepository pozycje, IRuleSetResolver reguly, RejestrJednostek jednostki, StawkiRyczaltu stawkiRyczaltu, ICustomFieldsService poleWlasne, ICustomFieldsAccessor accessor,
    ITranslator translator, ITenantContext tenant, IIdGenerator ids, TimeProvider time) : IExchangeEntity
{
    // Sprawdzane w wierszu, a nie jako wymagane kolumny: do aktualizacji cennika wystarczą kod i cena.
    private static readonly string[] WymaganePrzyDodaniu = ["nazwa", "rodzaj", "jednostka", "cenaNetto"];

    public string Code => "katalog";

    public string Name => translator.T("wymiana.katalog.nazwa");

    public string ReadPermission => "katalog.odczyt";

    public string WritePermission => "katalog.edycja";

    public IReadOnlyList<ExchangeFilter> Filters =>
    [
        new("rodzaj", translator.T("wymiana.katalog.pole.rodzaj"), ExchangeFieldType.Choice, Enum.GetNames<RodzajPozycji>()),
        new("zarchiwizowane", translator.T("wymiana.katalog.filtr_zarchiwizowane"), ExchangeFieldType.Bool),
    ];

    private ExchangeField Pole(string klucz, string etykieta, ExchangeFieldType typ, string[] aliasy, bool wymagane = false, IReadOnlyList<string>? opcje = null, bool podpowiedz = false) =>
        new(klucz, translator.T($"wymiana.katalog.pole.{etykieta}"), typ, wymagane, klucz == "kod", aliasy, opcje, Hint: podpowiedz ? translator.T($"wymiana.katalog.podpowiedz.{etykieta}") : null);

    public async Task<IReadOnlyList<ExchangeField>> FieldsAsync(CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(KatalogPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        return
        [
            Pole("kod", "kod", ExchangeFieldType.Text, ["sku", "symbol", "kod towaru", "indeks", "code"], true),
            Pole("nazwa", "nazwa", ExchangeFieldType.Text, ["nazwa towaru", "towar", "usluga", "name"], podpowiedz: true),
            Pole("rodzaj", "rodzaj", ExchangeFieldType.Choice, ["typ", "type"], opcje: Enum.GetNames<RodzajPozycji>(), podpowiedz: true),
            Pole("jednostka", "jednostka", ExchangeFieldType.Text, ["jm", "j.m.", "jednostka miary", "unit"], podpowiedz: true),
            Pole("cenaNetto", "cena_netto", ExchangeFieldType.Number, ["cena", "cena sprzedazy netto", "net price", "price"], podpowiedz: true),
            Pole("waluta", "waluta", ExchangeFieldType.Text, ["currency"], podpowiedz: true),
            Pole("stawkaVat", "stawka_vat", ExchangeFieldType.Text, ["vat", "vat %", "vat rate"], podpowiedz: true),
            Pole("stawkaRyczaltu", "stawka_ryczaltu", ExchangeFieldType.Text, ["ryczalt", "lump-sum rate"], podpowiedz: true),
            Pole("pkwiu", "pkwiu", ExchangeFieldType.Text, ["kod pkwiu"]),
            Pole("cn", "cn", ExchangeFieldType.Text, ["kod cn", "cn code"]),
            Pole("kodGtu", "kod_gtu", ExchangeFieldType.Text, ["gtu"], podpowiedz: true),
            Pole("opis", "opis", ExchangeFieldType.Text, ["uwagi", "description"]),
            .. PolaWlasneWymiany.Kolumny(poleWlasne.Loaded(KatalogPolaWlasne.EntityType)),
        ];
    }

    // ---------- Import ----------

    /// <summary>Wiersz jako dane pozycji; puste komórki zostawiają wartość istniejącej pozycji.</summary>
    private (PozycjaKataluguDane Dane, List<ExchangeIssue> Problemy) Czytaj(IReadOnlyDictionary<string, string?> v, ExchangeRowContext ctx, PozycjaKatalogu? p)
    {
        var problemy = new List<ExchangeIssue>();
        string? T(string klucz) => v.TryGetValue(klucz, out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
        foreach (var klucz in WymaganePrzyDodaniu.Where(k => p is null && T(k) is null))
        {
            problemy.Add(new(klucz, "wymiana.wymagane", translator.T("wymiana.katalog.wymagane")));
        }

        var rodzaj = p?.Rodzaj ?? RodzajPozycji.Towar;
        if (T("rodzaj") is { } podany)
        {
            var n = WymianaSupport.NormalizeHeader(podany);
            var znalezione = Enum.GetValues<RodzajPozycji>().Where(r => WymianaSupport.NormalizeHeader(r.ToString()) == n).ToList();
            if (znalezione.Count == 1)
            {
                rodzaj = znalezione[0];
            }
            else
            {
                problemy.Add(new("rodzaj", "wymiana.wartosc", translator.T("wymiana.katalog.rodzaj_nieznany", podany)));
            }
        }

        var cena = p?.CenaNetto ?? 0m;
        if (T("cenaNetto") is { } tekst)
        {
            if (ExchangeValues.ParseDecimal(tekst, ctx.Options) is { } kwota)
            {
                cena = kwota;
            }
            else
            {
                problemy.Add(new("cenaNetto", "wymiana.wartosc", translator.T("wymiana.katalog.liczba", tekst)));
            }
        }

        var wlasne = PolaWlasneWymiany.Czytaj(poleWlasne.Loaded(KatalogPolaWlasne.EntityType), v, ctx.Options, problemy);
        var dane = new PozycjaKataluguDane(
            T("kod"), T("nazwa") ?? p?.Nazwa, rodzaj, Jednostka(T("jednostka")) ?? p?.Jednostka, cena, T("waluta")?.ToUpperInvariant() ?? p?.Waluta, Stawka(T("stawkaVat"), ctx.Options) ?? p?.StawkaVat,
            T("pkwiu") ?? p?.Pkwiu, T("cn") ?? p?.Cn, T("opis") ?? p?.Opis, wlasne.Count == 0 ? null : wlasne, Stawka(T("stawkaRyczaltu"), ctx.Options) ?? p?.StawkaRyczaltu, T("kodGtu") ?? p?.KodGtu);
        return (dane, problemy);
    }

    /// <summary>Inne programy zapisują skrót albo nazwę jednostki; nieznany tekst zostaje i odrzuca go słownik.</summary>
    private string? Jednostka(string? tekst)
    {
        var szukana = tekst?.TrimEnd('.');
        return szukana is null
            ? null
            : jednostki.Wszystkie.FirstOrDefault(j => new[] { j.Klucz, j.Skrot.TrimEnd('.'), j.Nazwa }.Contains(szukana, StringComparer.OrdinalIgnoreCase))?.Klucz ?? tekst;
    }

    /// <summary>„23%”, „23,00” i „8,5%” to klucze <c>23</c> i <c>8.5</c>; klucze słowne (np. <c>zw</c>) zostają bez zmian.</summary>
    private static string? Stawka(string? tekst, OpcjeFormatu opcje)
    {
        var bez = tekst?.TrimEnd('%').TrimEnd();
        return bez is not null && ExchangeValues.ParseDecimal(bez, opcje) is { } liczba ? liczba.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : bez;
    }

    private async Task<PozycjaKatalogu?> IstniejacaAsync(IReadOnlyDictionary<string, string?> v, CancellationToken ct) =>
        v.TryGetValue("kod", out var kod) && !string.IsNullOrWhiteSpace(kod) ? await pozycje.FindByKodAsync(PozycjaKatalogu.NormalizujKod(kod), null, ct).ConfigureAwait(false) : null;

    public async Task<ExchangeRowCheck> CheckAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        await poleWlasne.PreloadAsync(KatalogPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var pozycja = await IstniejacaAsync(values, cancellationToken).ConfigureAwait(false);
        if (pozycja is not null && context.Mode == ExchangeImportMode.Skip)
        {
            return new ExchangeRowCheck(ExchangeRowAction.Skip, pozycja.Kod, []);
        }

        var (dane, problemy) = Czytaj(values, context, pozycja);
        if (problemy.Count == 0)
        {
            problemy.AddRange(await SprawdzAsync(dane, pozycja, cancellationToken).ConfigureAwait(false));
        }

        return new ExchangeRowCheck(
            problemy.Count > 0 ? ExchangeRowAction.Error : pozycja is null ? ExchangeRowAction.Create : ExchangeRowAction.Update, PozycjaKatalogu.NormalizujKod(dane.Kod), problemy);
    }

    /// <summary>Te same reguły co przy zapisie, na pozycji próbnej, która nie trafia do repozytorium.</summary>
    private async Task<IEnumerable<ExchangeIssue>> SprawdzAsync(PozycjaKataluguDane dane, PozycjaKatalogu? pozycja, CancellationToken ct)
    {
        IEnumerable<ExchangeIssue> Problemy(Error e) => e.Details is { Count: > 0 } d
            ? d.SelectMany(p => p.Value.Select(m => new ExchangeIssue(p.Key, e.Code, m)))
            : [new ExchangeIssue(null, e.Code, translator.Translate(e))];

        if (pozycja is { Zarchiwizowana: true })
        {
            return Problemy(PozycjaKatalogu.JestZarchiwizowana);
        }

        var proba = PozycjaKatalogu.Utworz(new PozycjaKataloguId(ids.NewId()), tenant.Current!.Value, dane.DoDomeny(), time.GetUtcNow());
        if (proba.IsFailure)
        {
            return Problemy(proba.Error);
        }

        var slowniki = await KatalogSupport.SprawdzSlownikiAsync(
            reguly, jednostki, stawkiRyczaltu, proba.Value, pozycja is null ? null : WartosciSlownikowe.Z(pozycja), DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), ct).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return Problemy(slowniki.Error);
        }

        if (pozycja is not null)
        {
            accessor.Set(proba.Value, accessor.Get(pozycja));
        }

        var pola = await poleWlasne.ApplyAsync(KatalogPolaWlasne.EntityType, proba.Value, proba.Value.Id.Value, dane.PolaWlasne, pozycja is null, ct).ConfigureAwait(false);
        return pola.IsFailure ? Problemy(pola.Error) : [];
    }

    public async Task<Result<ExchangeRowAction>> ApplyAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        await poleWlasne.PreloadAsync(KatalogPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var pozycja = await IstniejacaAsync(values, cancellationToken).ConfigureAwait(false);
        if (pozycja is not null && context.Mode == ExchangeImportMode.Skip)
        {
            return ExchangeRowAction.Skip;
        }

        var (dane, problemy) = Czytaj(values, context, pozycja);
        if (problemy.Count > 0)
        {
            return Error.Validation(problemy[0].Code, problemy[0].Message);
        }

        if (pozycja is null)
        {
            var nowa = await new UtworzPozycjeKataloguHandler(pozycje, tenant, ids, time, poleWlasne, reguly, jednostki, stawkiRyczaltu)
                .Handle(new UtworzPozycjeKatalogu(dane), cancellationToken).ConfigureAwait(false);
            return nowa.IsFailure ? nowa.Error : ExchangeRowAction.Create;
        }

        var zmieniona = await new ZmienPozycjeKataloguHandler(pozycje, poleWlasne, reguly, jednostki, time, stawkiRyczaltu)
            .Handle(new ZmienPozycjeKatalogu(pozycja.Id.Value, dane), cancellationToken).ConfigureAwait(false);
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

        RodzajPozycji? rodzaj = request.Filters.TryGetValue("rodzaj", out var r) && Enum.TryParse<RodzajPozycji>(r, true, out var wybrany) ? wybrany : null;
        var archiwum = request.Filters.TryGetValue("zarchiwizowane", out var filtr) && ExchangeValues.ParseBool(filtr) == true;
        var znalezione = await pozycje.SearchAsync(new KryteriaKatalogu(null, rodzaj, null, null, archiwum, "kod", false, 0, request.MaxRows), cancellationToken).ConfigureAwait(false);
        var wiersze = new List<IReadOnlyList<object?>>();
        foreach (var p in znalezione.Take(request.MaxRows))
        {
            var pw = await poleWlasne.ReadAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, false, cancellationToken).ConfigureAwait(false);
            wiersze.Add([.. pola.Select(f => f.Custom ? PolaWlasneWymiany.Wartosc(pw, f) : Wartosc(p, f.Key))]);
        }

        return new ExchangeExportData(Code, Name, pola, wiersze, time.GetUtcNow(), znalezione.Count > request.MaxRows);
    }

    private static object? Wartosc(PozycjaKatalogu p, string klucz) => klucz switch
    {
        "kod" => p.Kod,
        "nazwa" => p.Nazwa,
        "rodzaj" => p.Rodzaj.ToString(),
        "jednostka" => p.Jednostka,
        "cenaNetto" => p.CenaNetto,
        "waluta" => p.Waluta,
        "stawkaVat" => p.StawkaVat,
        "stawkaRyczaltu" => p.StawkaRyczaltu,
        "pkwiu" => p.Pkwiu,
        "cn" => p.Cn,
        "kodGtu" => p.KodGtu,
        "opis" => p.Opis,
        _ => null,
    };
}
