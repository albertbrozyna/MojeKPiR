using MojeKpir.Application.Kalendarz;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Reguly;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Infrastructure.Kalendarz;

/// <summary>
/// Dni ustawowo wolne z danych reguły <c>kalendarz.dni_wolne</c> (wersja obowiązująca 31 grudnia danego roku). Sprawdzanie dnia jest synchroniczne, więc dane pochodzą
/// z pliku reguł w bibliotece — zweryfikowany rekord w bazie jest z nim identyczny (pilnuje tego <see cref="RuleDataSeeder"/>).
/// </summary>
internal sealed class DniWolneZRegul(MojeKpir.Application.Reguly.IRuleValueSerializer serializer) : IDniWolneZrodlo
{
    private static readonly Lazy<IReadOnlyList<WartoscReguly>> Wersje = new(() =>
        [.. RuleDataSeeder.EmbeddedFiles([typeof(DniWolneZRegul).Assembly]).SelectMany(f => RuleFileParser.Parse(f.Json, f.Name)).Where(w => w.Klucz == KalendarzRuleKeys.DniWolne.Name)]);

    public string Kod => "ustawowe";

    public IReadOnlyCollection<DateOnly> DniWolne(int rok)
    {
        var koniec = new DateOnly(rok, 12, 31);
        return Wersje.Value.FirstOrDefault(w => w.ObowiazujeOd <= koniec && (w.ObowiazujeDo is null || w.ObowiazujeDo >= koniec)) is { } wersja
            ? serializer.Deserialize<DniUstawowoWolne>(wersja.WartoscJson).Value.Dla(rok)
            : [];
    }
}
