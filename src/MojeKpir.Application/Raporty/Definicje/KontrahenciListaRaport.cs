using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.PolaWlasne.Hosts;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>
/// Raport „Lista kontrahentów”: kolumny stałe + po jednej kolumnie na aktywne (niewrażliwe) pole własne kontrahenta + liczba załączników
/// (tylko dla użytkownika z <c>zalaczniki.odczyt</c>). Dane z repozytorium kontrahentów (filtr EF + RLS) — tylko bieżący tenant.
/// </summary>
internal sealed class KontrahenciListaRaport(IKontrahentRepository kontrahenci, ICustomFieldsService poleWlasne, IZalacznikiCounter zalaczniki) : IReportDefinition
{
    public const string PolePrefix = "pole.";

    public string Code => "kontrahenci.lista";

    public string Name => "Lista kontrahentów";

    public string Description => "Kontrahenci z danymi podstawowymi, polami własnymi i liczbą załączników.";

    public string? RequiredPermission => "kontrahenci.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters { get; } =
    [
        new("fraza", "Fraza (nazwa lub NIP)", ReportParameterType.Text, MaxLength: 100),
        new("oznaczenie", "Oznaczenie", ReportParameterType.Choice, Options: [new("dostawca", "Dostawca"), new("odbiorca", "Odbiorca")]),
        new("kraj", "Kraj (kod 2-literowy)", ReportParameterType.Text, MaxLength: 2),
        new("zarchiwizowani", "Zarchiwizowani", ReportParameterType.Bool, Default: "false"),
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

        var kraj = parameters.Text("kraj");
        if (kraj is { Length: not 2 })
        {
            return Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", new Dictionary<string, string[]> { ["parametry.kraj"] = ["Kod kraju ma 2 litery."] });
        }

        await poleWlasne.PreloadAsync(KontrahentPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var definicje = poleWlasne.Loaded(KontrahentPolaWlasne.EntityType).Where(d => !d.Wrazliwe).OrderBy(d => d.Kolejnosc).ThenBy(d => d.Klucz, StringComparer.Ordinal).ToList();
        var zZalacznikami = context.HasPermission("zalaczniki.odczyt");

        var oznaczenie = parameters.Choice("oznaczenie");
        var kryteria = new KryteriaKontrahentow(
            fraza, oznaczenie == "dostawca" ? true : null, oznaczenie == "odbiorca" ? true : null, kraj?.ToUpperInvariant(), parameters.Bool("zarchiwizowani"),
            "nazwa", false, 0, context.MaxRows);
        var lista = await kontrahenci.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        var obcieto = lista.Count > context.MaxRows;
        var strona = lista.Take(context.MaxRows).ToList();

        IReadOnlyDictionary<Guid, int> liczniki = zZalacznikami
            ? await zalaczniki.CountAsync(KontrahentPolaWlasne.EntityType, [.. strona.Select(k => k.Id.Value)], cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, int>();

        var kolumny = new List<ReportColumn>
        {
            new("nazwa", "Nazwa", ReportColumnType.Text),
            new("identyfikator", "Identyfikator (NIP)", ReportColumnType.Text),
            new("kraj", "Kraj", ReportColumnType.Text),
            new("email", "E-mail", ReportColumnType.Text),
            new("telefon", "Telefon", ReportColumnType.Text),
            new("dostawca", "Dostawca", ReportColumnType.Bool),
            new("odbiorca", "Odbiorca", ReportColumnType.Bool),
            new("zarchiwizowany", "Zarchiwizowany", ReportColumnType.Bool),
            new("utworzono", "Utworzono", ReportColumnType.Date),
        };
        kolumny.AddRange(definicje.Select(d => new ReportColumn(PolePrefix + d.Klucz, d.Etykieta, TypKolumny(d.Typ))));
        if (zZalacznikami)
        {
            kolumny.Add(new ReportColumn("zalaczniki", "Załączniki", ReportColumnType.Whole));
        }

        var wiersze = new List<IReadOnlyList<object?>>(strona.Count);
        foreach (var k in strona)
        {
            var pola = definicje.Count == 0
                ? null
                : await poleWlasne.ReadAsync(KontrahentPolaWlasne.EntityType, k, k.Id.Value, false, cancellationToken).ConfigureAwait(false);
            var wiersz = new List<object?>
            {
                k.Nazwa, k.Identyfikator, k.Kraj, k.Email, k.Telefon, k.Dostawca, k.Odbiorca, k.Zarchiwizowany, DateOnly.FromDateTime(k.UtworzonoO.UtcDateTime),
            };
            foreach (var d in definicje)
            {
                wiersz.Add(pola is not null && pola.TryGetValue(d.Klucz, out var wartosc) ? Komorka(TypKolumny(d.Typ), wartosc) : null);
            }

            if (zZalacznikami)
            {
                wiersz.Add(liczniki.GetValueOrDefault(k.Id.Value));
            }

            wiersze.Add(wiersz);
        }

        return new ReportResult(kolumny, wiersze, obcieto);
    }

    private static ReportColumnType TypKolumny(string typPola) => typPola switch
    {
        "number" or "integer" or "decimal" => ReportColumnType.Number,
        "bool" or "boolean" => ReportColumnType.Bool,
        _ => ReportColumnType.Text,
    };

    private static object? Komorka(ReportColumnType typ, FieldNode wartosc) => wartosc.Kind switch
    {
        FieldKind.Null => null,
        FieldKind.True or FieldKind.False => typ == ReportColumnType.Bool ? wartosc.GetBoolean() : (wartosc.GetBoolean() ? "tak" : "nie"),
        FieldKind.Number => wartosc.TryGetDecimal(out var liczba) ? (typ == ReportColumnType.Number ? liczba : liczba.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null,
        FieldKind.Text => wartosc.GetString(),
        FieldKind.Map when wartosc.TryGetProperty("kwota", out var kwota) && wartosc.TryGetProperty("waluta", out var waluta) => $"{kwota.GetString()} {waluta.GetString()}",
        FieldKind.List => string.Join(", ", wartosc.EnumerateArray().Select(e => e.Kind == FieldKind.Text ? e.GetString() : e.ToJson())),
        _ => wartosc.ToJson(),
    };
}
