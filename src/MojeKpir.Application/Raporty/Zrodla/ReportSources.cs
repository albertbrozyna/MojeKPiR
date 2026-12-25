using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Raporty;

/// <summary>
/// Pole źródła danych. <see cref="RequiredPermission"/> — dodatkowe uprawnienie do pola (obok uprawnienia źródła); <see cref="CurrencyField"/> — pole z walutą kwoty
/// (kwot w różnych walutach się nie sumuje); <see cref="EmptyMeansUnknown"/> — pusta kwota to brak danych (np. faktura w walucie bez kursu), więc suma z nią też jest pusta,
/// zamiast wyglądać na pełną; <see cref="Sensitive"/> — pole szyfrowane: wartości filtra nie wolno zapisać w definicji; <see cref="Options"/> — kody wartości z etykietami: filtr porównuje kod, wynik pokazuje etykietę.
/// </summary>
public sealed record ReportSourceField(
    string Key, string Label, ReportColumnType Type, bool Summable = false, string? RequiredPermission = null, string? CurrencyField = null,
    IReadOnlyList<ReportParameterOption>? Options = null, bool EmptyMeansUnknown = false,
    bool Sensitive = false);

/// <summary>Zapytanie do źródła: okres (oba dni wliczone, tylko źródła z <see cref="IReportSource.PeriodField"/>), potrzebne pola i limit rekordów.</summary>
public sealed record ReportSourceQuery(DateOnly? From, DateOnly? To, IReadOnlyList<string> Fields, int MaxRows);

/// <summary>
/// Źródło danych raportów definiowanych przez użytkownika (ADR-102). Nowe źródło = nowa klasa w rdzeniu albo pluginie. Czyta wyłącznie dane bieżącej firmy
/// (repozytoria z filtrem EF i RLS) i podaje kwoty zapisane przez moduł źródłowy — niczego nie liczy na nowo.
/// </summary>
public interface IReportSource
{
    string Code { get; }

    string Name { get; }

    string Description { get; }

    string RequiredPermission { get; }

    /// <summary>Pole daty, według którego działa okres raportu; <c>null</c> — źródło bez okresu.</summary>
    string? PeriodField { get; }

    Task<IReadOnlyList<ReportSourceField>> FieldsAsync(CancellationToken cancellationToken);

    /// <summary>Wiersze z wartościami w kolejności <see cref="ReportSourceQuery.Fields"/>; więcej niż <see cref="ReportSourceQuery.MaxRows"/> oznacza przekroczony limit.</summary>
    Task<IReadOnlyList<IReadOnlyList<object?>>> RowsAsync(ReportSourceQuery query, CancellationToken cancellationToken);
}

/// <summary>Rejestr źródeł; zduplikowany kod jest błędem startu.</summary>
public sealed class ReportSources
{
    private readonly Dictionary<string, IReportSource> _wgKodu = new(StringComparer.Ordinal);

    public ReportSources(IEnumerable<IReportSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        foreach (var s in sources)
        {
            if (!_wgKodu.TryAdd(s.Code, s))
            {
                throw new InvalidOperationException($"Zduplikowany kod źródła raportu '{s.Code}'.");
            }
        }
    }

    public IReadOnlyCollection<IReportSource> All => _wgKodu.Values;

    public IReportSource? Find(string? code) => code is null ? null : _wgKodu.GetValueOrDefault(code);
}

/// <summary>Wspólna baza źródeł: pole to definicja i funkcja odczytu z rekordu. Teksty z kluczy <c>raport.zrodlo.{kod}.*</c> i <c>raport.pole.*</c>.</summary>
public abstract class ReportSource<TRow>(ITranslator translator) : IReportSource
{
    protected sealed record Pole(ReportSourceField Definicja, Func<TRow, object?> Wartosc);

    public abstract string Code { get; }

    public string Name => translator.T($"raport.zrodlo.{Code}.nazwa");

    public string Description => translator.T($"raport.zrodlo.{Code}.opis");

    public abstract string RequiredPermission { get; }

    public abstract string? PeriodField { get; }

    protected ITranslator Translator => translator;

    public async Task<IReadOnlyList<ReportSourceField>> FieldsAsync(CancellationToken cancellationToken) =>
        [.. (await PolaAsync(cancellationToken).ConfigureAwait(false)).Select(p => p.Definicja)];

    public async Task<IReadOnlyList<IReadOnlyList<object?>>> RowsAsync(ReportSourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var pola = (await PolaAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.Definicja.Key, p => p.Wartosc, StringComparer.Ordinal);
        var odczyt = query.Fields.Select(k => pola[k]).ToArray();
        return [.. (await RekordyAsync(query, cancellationToken).ConfigureAwait(false)).Select(r => (IReadOnlyList<object?>)Array.ConvertAll(odczyt, o => o(r)))];
    }

    protected abstract Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken);

    protected abstract Task<IReadOnlyList<TRow>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken);

    protected Pole Tekst(string klucz, Func<TRow, object?> wartosc, IReadOnlyList<ReportParameterOption>? opcje = null, string? uprawnienie = null) =>
        new(new ReportSourceField(klucz, Etykieta(klucz), ReportColumnType.Text, RequiredPermission: uprawnienie, Options: opcje), wartosc);

    protected Pole Data(string klucz, Func<TRow, object?> wartosc) => new(new ReportSourceField(klucz, Etykieta(klucz), ReportColumnType.Date), wartosc);

    protected Pole TakNie(string klucz, Func<TRow, object?> wartosc) => new(new ReportSourceField(klucz, Etykieta(klucz), ReportColumnType.Bool), wartosc);

    /// <summary>Kwota w złotych.</summary>
    protected Pole Zlote(string klucz, Func<TRow, object?> wartosc, bool pusteToBrakDanych = false) =>
        new(new ReportSourceField(klucz, Etykieta(klucz), ReportColumnType.Money, Summable: true, EmptyMeansUnknown: pusteToBrakDanych), wartosc);

    /// <summary>Kwota w walucie z pola <c>waluta</c>.</summary>
    protected Pole Kwota(string klucz, Func<TRow, object?> wartosc) =>
        new(new ReportSourceField(klucz, Etykieta(klucz), ReportColumnType.Money, Summable: true, CurrencyField: "waluta"), wartosc);

    protected Pole Liczba(string klucz, Func<TRow, object?> wartosc, bool sumowalne = true) =>
        new(new ReportSourceField(klucz, Etykieta(klucz), ReportColumnType.Number, Summable: sumowalne), wartosc);

    protected IReadOnlyList<ReportParameterOption> Opcje<TEnum>(string prefiks)
        where TEnum : struct, Enum => [.. Enum.GetNames<TEnum>().Select(n => new ReportParameterOption(n, translator.T($"{prefiks}.{n}")))];

    /// <summary>Etykieta pola: własna źródła albo wspólna.</summary>
    protected string Etykieta(string klucz) => translator.Has($"raport.pole.{Code}.{klucz}") ? translator.T($"raport.pole.{Code}.{klucz}") : translator.T($"raport.pole.{klucz}");
}
