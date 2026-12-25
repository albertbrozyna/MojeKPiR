using System.Globalization;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.PolaWlasne.Hosts;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kontrahenci;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Kontrahenci z polami własnymi; pola wrażliwe wymagają <see cref="RaportySupport.UprawnienieWrazliwe"/> i są odszyfrowywane tylko, gdy raport ich używa.</summary>
internal sealed class KontrahenciZrodlo(IKontrahentRepository kontrahenci, ICustomFieldsService poleWlasne, ITranslator translator) : ReportSource<KontrahenciZrodlo.Rekord>(translator)
{
    private const string Prefiks = "pole.";

    internal sealed record Rekord(Kontrahent Kontrahent, IReadOnlyDictionary<string, FieldNode>? Pola);

    public override string Code => "kontrahenci";

    public override string RequiredPermission => "kontrahenci.odczyt";

    public override string? PeriodField => null;

    protected override async Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(KontrahentPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        return
        [
            Tekst("nazwa", r => r.Kontrahent.Nazwa),
            Tekst("nip", r => r.Kontrahent.Nip),
            Tekst("kraj", r => r.Kontrahent.Kraj),
            Tekst("miejscowosc", r => r.Kontrahent.Adres?.Miejscowosc),
            Tekst("email", r => r.Kontrahent.Email),
            Tekst("telefon", r => r.Kontrahent.Telefon),
            TakNie("dostawca", r => r.Kontrahent.Dostawca),
            TakNie("odbiorca", r => r.Kontrahent.Odbiorca),
            TakNie("zarchiwizowany", r => r.Kontrahent.Zarchiwizowany),
            Data("utworzono", r => DateOnly.FromDateTime(r.Kontrahent.UtworzonoO.UtcDateTime)),
            .. poleWlasne.Loaded(KontrahentPolaWlasne.EntityType).OrderBy(d => d.Kolejnosc).ThenBy(d => d.Klucz, StringComparer.Ordinal).Select(d =>
            {
                var typ = d.Typ switch
                {
                    "integer" or "decimal" => ReportColumnType.Number,
                    "bool" => ReportColumnType.Bool,
                    "date" => ReportColumnType.Date,
                    _ => ReportColumnType.Text,
                };
                return new Pole(
                    new ReportSourceField(
                        Prefiks + d.Klucz, Translator.Label(d.Etykieta), typ, Summable: typ == ReportColumnType.Number, RequiredPermission: d.Wrazliwe ? RaportySupport.UprawnienieWrazliwe : null,
                        Sensitive: d.Wrazliwe),
                    r => r.Pola is not null && r.Pola.TryGetValue(d.Klucz, out var w) ? Wartosc(typ, w) : null);
            }),
        ];
    }

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        var lista = new List<Kontrahent>();
        foreach (var zarchiwizowani in new[] { false, true })
        {
            lista.AddRange(await kontrahenci.SearchAsync(new KryteriaKontrahentow(null, null, null, null, zarchiwizowani, "nazwa", false, 0, query.MaxRows), cancellationToken).ConfigureAwait(false));
        }

        var uzyte = query.Fields.Where(f => f.StartsWith(Prefiks, StringComparison.Ordinal)).Select(f => f[Prefiks.Length..]).ToHashSet(StringComparer.Ordinal);
        var wrazliwe = poleWlasne.Loaded(KontrahentPolaWlasne.EntityType).Any(d => d.Wrazliwe && uzyte.Contains(d.Klucz));
        var wynik = new List<Rekord>(lista.Count);
        foreach (var k in lista)
        {
            wynik.Add(new Rekord(k, uzyte.Count == 0 ? null : await poleWlasne.ReadAsync(KontrahentPolaWlasne.EntityType, k, k.Id.Value, wrazliwe, cancellationToken).ConfigureAwait(false)));
        }

        return wynik;
    }

    private static object? Wartosc(ReportColumnType typ, FieldNode w) => (typ, w.Kind) switch
    {
        (_, FieldKind.Null) => null,
        (ReportColumnType.Number, FieldKind.Number) => w.TryGetDecimal(out var l) ? l : null,
        (ReportColumnType.Number, FieldKind.Text) => decimal.TryParse(w.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var l) ? l : null,
        (ReportColumnType.Bool, FieldKind.True or FieldKind.False) => w.GetBoolean(),
        (ReportColumnType.Date, FieldKind.Text) => DateOnly.TryParseExact(w.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
        (ReportColumnType.Text, FieldKind.Text) => w.GetString(),
        (ReportColumnType.Text, FieldKind.Map) when w.TryGetProperty("kwota", out var kwota) && w.TryGetProperty("waluta", out var waluta) => $"{kwota.GetString()} {waluta.GetString()}",
        (ReportColumnType.Text, FieldKind.List) => string.Join(", ", w.EnumerateArray().Select(e => e.Kind == FieldKind.Text ? e.GetString() : e.ToJson())),
        (ReportColumnType.Text, _) => w.ToJson(),
        _ => null,
    };
}
