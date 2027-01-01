using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Kpir;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>Kwoty, które reguła księgowania wpisałaby dziś do księgi z dokumentu. Niczego nie zapisuje — służy do porównania z istniejącym zapisem.</summary>
public sealed class KwotyZDokumentu(RejestrReguKsiegowania reguly, IRuleSetResolver zestawy)
{
    /// <summary>Kwoty wg pól wzoru bez pól wyliczanych i zer; <c>null</c>, gdy reguły albo wzoru nie da się zastosować.</summary>
    public async Task<(WzorKpir Wzor, IReadOnlyDictionary<string, decimal> Kwoty)?> PoliczAsync(DokumentDoKsiegowania dokument, string kodReguly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        if (reguly.Znajdz(kodReguly) is not { } regula || !regula.Obsluguje(dokument)
            || await DaneAsync(regula, dokument.DataWystawienia, cancellationToken).ConfigureAwait(false) is not { } wstepne)
        {
            return null;
        }

        var data = regula.DataZdarzenia(dokument, wstepne);
        var wzor = await KsiegaKpirSupport.WzorAsync(zestawy, data, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure || await DaneAsync(regula, data, cancellationToken).ConfigureAwait(false) is not { } dane)
        {
            return null;
        }

        var propozycja = regula.Zaproponuj(dokument, new KontekstKsiegowania(wzor.Value, dane));
        return propozycja.IsFailure ? null : (wzor.Value, Wlasne(wzor.Value, propozycja.Value.Dane.Kwoty ?? new Dictionary<string, decimal>()));
    }

    /// <summary>Przychód i koszty wpisane wprost: bez pól wyliczanych, zer i kolumn pomocniczych (B+R, wolna), które użytkownik dopisuje sam.</summary>
    public static IReadOnlyDictionary<string, decimal> Wlasne(WzorKpir wzor, IReadOnlyDictionary<string, decimal> kwoty)
    {
        ArgumentNullException.ThrowIfNull(wzor);
        ArgumentNullException.ThrowIfNull(kwoty);
        return kwoty.Where(k => k.Value != 0m && wzor.Pole(k.Key) is { SumaZ: null, Grupa: GrupaPolaKpir.Przychod or GrupaPolaKpir.ZakupTowarow or GrupaPolaKpir.Wydatki }).ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
    }

    private async Task<RegulaKsiegowaniaKpir?> DaneAsync(IPostingRule regula, DateOnly data, CancellationToken ct) =>
        (await zestawy.ForAsync(data, ct).ConfigureAwait(false)).Get(regula.KluczDanych) is { IsSuccess: true } dane
            ? dane.Value.FirstOrDefault(r => string.Equals(r.Kod, regula.Kod, StringComparison.Ordinal)) : null;
}
