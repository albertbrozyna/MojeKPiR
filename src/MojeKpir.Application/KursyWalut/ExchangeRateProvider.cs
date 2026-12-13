using Microsoft.Extensions.Options;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.KursyWalut;

/// <summary>
/// Cache-first nad <see cref="IExchangeRateSource"/>: okno <c>[dzień − N, dzień − 1]</c> jest „zamknięte” (wolno ufać cache), gdy zakończyło się
/// w przeszłości i zostało w całości pobrane (rekord pokrycia); w przeciwnym razie pobiera okno ze źródła i zapisuje je w cache.
/// Wybór kursu to czysta funkcja <see cref="SeriaKursow.OstatniPrzedDniem"/>.
/// </summary>
public sealed class ExchangeRateProvider(IExchangeRateStore store, IExchangeRateSource source, TimeProvider time, IOptions<KursyWalutOptions> options)
    : IExchangeRateProvider
{
    public async Task<Result<KursWaluty>> OstatniPrzedDniemAsync(string waluta, DateOnly dzien, TabelaKursow? tabela, CancellationToken cancellationToken)
    {
        var kod = waluta?.Trim().ToUpperInvariant();
        if (kod is not { Length: 3 } || !kod.All(char.IsAsciiLetterUpper) || kod == "PLN")
        {
            return Error.Validation("kursy.waluta_niepoprawna", "Podaj kod waluty obcej (3 litery, ISO 4217, bez PLN).");
        }

        var tabele = tabela is { } t ? [t] : new[] { TabelaKursow.A, TabelaKursow.B };
        Error? ostatniBlad = null;
        foreach (var tab in tabele)
        {
            var wynik = await SzukajAsync(kod, tab, dzien, cancellationToken).ConfigureAwait(false);
            if (wynik.IsSuccess)
            {
                return wynik;
            }

            if (wynik.Error.Type != ErrorType.NotFound)
            {
                return wynik;
            }

            ostatniBlad = wynik.Error;
        }

        return ostatniBlad!;
    }

    private async Task<Result<KursWaluty>> SzukajAsync(string waluta, TabelaKursow tabela, DateOnly dzien, CancellationToken ct)
    {
        var ustawienia = options.Value;
        var oknoOd = dzien.AddDays(-Math.Max(1, ustawienia.OknoWsteczDni));
        var oknoDo = dzien.AddDays(-1);
        var wczoraj = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-1);

        IReadOnlyList<KursWaluty> seria;
        if (oknoDo <= wczoraj && await store.CoversAsync(waluta, tabela, oknoOd, oknoDo, ct).ConfigureAwait(false))
        {
            seria = await store.ListAsync(waluta, tabela, oknoOd, oknoDo, ct).ConfigureAwait(false);
        }
        else
        {
            var pobrane = await source.PobierzSerieAsync(waluta, tabela, oknoOd, oknoDo, ct).ConfigureAwait(false);
            if (pobrane.IsFailure)
            {
                return pobrane.Error;
            }

            seria = pobrane.Value;
            // Pokrycie zapisujemy tylko dla okna zakończonego w przeszłości — kurs dnia bieżącego może jeszcze się pojawić.
            (string, TabelaKursow, DateOnly, DateOnly)? pokrycie = oknoDo <= wczoraj ? (waluta, tabela, oknoOd, oknoDo) : null;
            await store.SaveAsync([.. seria], source.Nazwa, pokrycie, time.GetUtcNow(), ct).ConfigureAwait(false);
        }

        return SeriaKursow.OstatniPrzedDniem(seria, waluta, tabela, dzien) is { } kurs
            ? kurs
            : Error.NotFound("kursy.brak_kursu", $"Brak opublikowanego kursu {waluta} (tabela {tabela}) w {ustawienia.OknoWsteczDni} dniach przed {dzien:yyyy-MM-dd}.");
    }
}
