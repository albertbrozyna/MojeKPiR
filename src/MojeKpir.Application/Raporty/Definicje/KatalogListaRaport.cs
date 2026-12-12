using MojeKpir.Application.Katalog;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Katalog;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>
/// Raport „Katalog towarów i usług”: kolumny stałe + po jednej kolumnie na aktywne (niewrażliwe) pole własne pozycji + liczba załączników
/// (tylko dla użytkownika z <c>zalaczniki.odczyt</c>). Dane z repozytorium katalogu (filtr EF + RLS) — tylko bieżący tenant.
/// </summary>
internal sealed class KatalogListaRaport(IPozycjaKatalogRepository pozycje, ICustomFieldsService poleWlasne, IZalacznikiCounter zalaczniki) : IReportDefinition
{
    public const string PolePrefix = "pole.";

    public string Code => "katalog.lista";

    public string Name => "Katalog towarów i usług";

    public string Description => "Pozycje katalogu z ceną, jednostką, stawką VAT, polami własnymi i liczbą załączników.";

    public string? RequiredPermission => "katalog.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters { get; } =
    [
        new("fraza", "Fraza (kod, nazwa, opis)", ReportParameterType.Text, MaxLength: 100),
        new("rodzaj", "Rodzaj", ReportParameterType.Choice, Options: [new("towar", "Towar"), new("usluga", "Usługa")]),
        new("zarchiwizowane", "Zarchiwizowane", ReportParameterType.Bool, Default: "false"),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        var fraza = parameters.Text("fraza");
        if (fraza is { Length: > 0 and < 2 })
        {
            return Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", new Dictionary<string, string[]> { ["parametry.fraza"] = ["Minimalna długość frazy: 2."] });
        }

        await poleWlasne.PreloadAsync(KatalogPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var definicje = poleWlasne.Loaded(KatalogPolaWlasne.EntityType).Where(d => !d.Wrazliwe).OrderBy(d => d.Kolejnosc).ThenBy(d => d.Klucz, StringComparer.Ordinal).ToList();
        var zZalacznikami = context.HasPermission("zalaczniki.odczyt");

        RodzajPozycji? rodzaj = Enum.TryParse<RodzajPozycji>(parameters.Choice("rodzaj"), true, out var r) ? r : null;
        var kryteria = new KryteriaKatalogu(fraza, rodzaj, null, null, parameters.Bool("zarchiwizowane"), "kod", false, 0, context.MaxRows);
        var lista = await pozycje.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        var obcieto = lista.Count > context.MaxRows;
        var strona = lista.Take(context.MaxRows).ToList();

        IReadOnlyDictionary<Guid, int> liczniki = zZalacznikami
            ? await zalaczniki.CountAsync(KatalogPolaWlasne.EntityType, [.. strona.Select(p => p.Id.Value)], cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, int>();

        var kolumny = new List<ReportColumn>
        {
            new("kod", "Kod (SKU)", ReportColumnType.Text),
            new("nazwa", "Nazwa", ReportColumnType.Text),
            new("rodzaj", "Rodzaj", ReportColumnType.Text),
            new("jednostka", "Jednostka", ReportColumnType.Text),
            new("cenaNetto", "Cena netto", ReportColumnType.Number),
            new("waluta", "Waluta", ReportColumnType.Text),
            new("stawkaVat", "Stawka VAT", ReportColumnType.Text),
            new("pkwiu", "PKWiU", ReportColumnType.Text),
            new("cn", "Kod CN", ReportColumnType.Text),
            new("zarchiwizowana", "Zarchiwizowana", ReportColumnType.Bool),
            new("utworzono", "Utworzono", ReportColumnType.Date),
        };
        kolumny.AddRange(definicje.Select(d => new ReportColumn(PolePrefix + d.Klucz, d.Etykieta, ReportColumnType.Text)));
        if (zZalacznikami)
        {
            kolumny.Add(new ReportColumn("zalaczniki", "Załączniki", ReportColumnType.Whole));
        }

        var wiersze = new List<IReadOnlyList<object?>>(strona.Count);
        foreach (var p in strona)
        {
            var pola = definicje.Count == 0
                ? null
                : await poleWlasne.ReadAsync(KatalogPolaWlasne.EntityType, p, p.Id.Value, false, cancellationToken).ConfigureAwait(false);
            var wiersz = new List<object?>
            {
                p.Kod, p.Nazwa, p.Rodzaj.ToString(), p.Jednostka, p.CenaNetto, p.Waluta, p.StawkaVat, p.Pkwiu, p.Cn, p.Zarchiwizowana, DateOnly.FromDateTime(p.UtworzonoO.UtcDateTime),
            };
            foreach (var d in definicje)
            {
                wiersz.Add(pola is not null && pola.TryGetValue(d.Klucz, out var wartosc) ? Komorka(wartosc) : null);
            }

            if (zZalacznikami)
            {
                wiersz.Add(liczniki.GetValueOrDefault(p.Id.Value));
            }

            wiersze.Add(wiersz);
        }

        return new ReportResult(kolumny, wiersze, obcieto);
    }

    private static string? Komorka(FieldNode wartosc) => wartosc.Kind switch
    {
        FieldKind.Null => null,
        FieldKind.True => "tak",
        FieldKind.False => "nie",
        FieldKind.Text => wartosc.GetString(),
        FieldKind.Number => wartosc.TryGetDecimal(out var liczba) ? liczba.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        FieldKind.Map when wartosc.TryGetProperty("kwota", out var kwota) && wartosc.TryGetProperty("waluta", out var waluta) => $"{kwota.GetString()} {waluta.GetString()}",
        FieldKind.List => string.Join(", ", wartosc.EnumerateArray().Select(e => e.Kind == FieldKind.Text ? e.GetString() : e.ToJson())),
        _ => wartosc.ToJson(),
    };
}
