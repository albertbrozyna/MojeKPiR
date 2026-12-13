using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.KursyWalut;

/// <summary>
/// Port: kurs waluty obcej względem PLN. Zwraca <b>surowy fakt publikacji</b> — ostatni kurs opublikowany przed podanym dniem.
/// Nie rozstrzyga, który dzień kursu stosuje VAT lub PIT (to reguły do weryfikacji, BACKLOG V-12/V-30). Adapter źródła (NBP, inny bank, plugin) = nowa klasa.
/// </summary>
public interface IExchangeRateProvider
{
    /// <summary>
    /// Ostatni kurs średni opublikowany <b>przed</b> dniem <paramref name="dzien"/> (data obowiązywania ściśle wcześniejsza).
    /// Gdy <paramref name="tabela"/> to <c>null</c>: tabela A, a przy braku waluty w A — tabela B.
    /// </summary>
    Task<Result<KursWaluty>> OstatniPrzedDniemAsync(string waluta, DateOnly dzien, TabelaKursow? tabela, CancellationToken cancellationToken);
}

/// <summary>Port zewnętrznego źródła kursów (adapter HTTP do NBP Web API). Pusta lista = brak publikacji w zakresie lub nieznana waluta.</summary>
public interface IExchangeRateSource
{
    string Nazwa { get; }

    Task<Result<IReadOnlyList<KursWaluty>>> PobierzSerieAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken);
}

/// <summary>Pamięć podręczna kursów (tabela globalna <c>kursy_walut</c> — dane referencyjne, nie tenantowe) wraz z zapisem pokrycia pobranych zakresów.</summary>
public interface IExchangeRateStore
{
    Task<IReadOnlyList<KursWaluty>> ListAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken);

    /// <summary>Czy zakres <c>[od, doDnia]</c> został już w całości pobrany ze źródła (a zatem brak kursu w cache oznacza brak publikacji).</summary>
    Task<bool> CoversAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken);

    /// <summary>Idempotentny zapis (istniejący kurs nie jest nadpisywany) oraz — opcjonalnie — rekordu pokrycia zakresu.</summary>
    Task SaveAsync(IReadOnlyCollection<KursWaluty> kursy, string zrodlo, (string Waluta, TabelaKursow Tabela, DateOnly Od, DateOnly Do)? pokrycie, DateTimeOffset teraz, CancellationToken cancellationToken);
}
