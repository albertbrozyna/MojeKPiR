using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Pit;

namespace MojeKpir.Application.Firmy;

/// <summary>
/// Stawki ryczałtu widziane przez firmę: lista z reguł <c>pit.ryczalt</c> i <c>pit.ryczalt_powiazani</c> i stawka domyślna z ustawień. Należy do rdzenia, bo stawkę wybiera się na fakturze i w katalogu
/// także przy wyłączonym module ryczałtu.
/// </summary>
public sealed class StawkiRyczaltu(IFirmaRepository firmy, IRuleSetResolver reguly)
{
    public const string Forma = "Ryczalt";

    public async Task<bool> CzyRyczaltAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.FormaOpodatkowania, dzien)?.Wartosc == Forma;

    public async Task<string?> DomyslnaAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.StawkaRyczaltu, dzien)?.Wartosc;

    /// <summary>Stawki obowiązujące w dniu; pusto, gdy reguły na ten dzień nie ma.</summary>
    public async Task<IReadOnlyList<StawkaRyczaltu>> StawkiAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var zasady = (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Ryczalt();
        return zasady.IsSuccess ? zasady.Value.Stawki : [];
    }

    /// <summary>Opcje pola wyboru; <c>null</c>, gdy firma nie jest w tym dniu na ryczałcie — wtedy pola się nie pokazuje.</summary>
    public async Task<IReadOnlyList<FieldOption>?> OpcjeAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        await CzyRyczaltAsync(dzien, cancellationToken).ConfigureAwait(false)
            ? [.. (await StawkiAsync(dzien, cancellationToken).ConfigureAwait(false)).Select(s => new FieldOption(s.Kod, Etykieta(s.Kod)))]
            : null;

    public static string Etykieta(string kod) => $"pit.ryczalt.{kod}";
}

/// <summary>Dozwolone wartości ustawienia, które wynikają z danych reguł, a nie ze słownika modelu (rejestr, OCP).</summary>
public interface IWartosciUstawienia
{
    RodzajUstawienia Rodzaj { get; }

    Task<IReadOnlyList<string>> DozwoloneAsync(DateOnly dzien, CancellationToken cancellationToken);
}

internal sealed class WartosciStawkiRyczaltu(StawkiRyczaltu stawki) : IWartosciUstawienia
{
    public RodzajUstawienia Rodzaj => RodzajUstawienia.StawkaRyczaltu;

    public async Task<IReadOnlyList<string>> DozwoloneAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        [.. (await stawki.StawkiAsync(dzien, cancellationToken).ConfigureAwait(false)).Select(s => s.Kod)];
}
