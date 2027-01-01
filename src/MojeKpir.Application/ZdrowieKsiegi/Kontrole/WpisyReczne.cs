using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Domain.Kpir;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Ręczne zapisy w księdze, którymi ktoś mógł ująć dokument sam. Zapis pasuje, gdy ma numer dokumentu (własny albo z KSeF) i tego samego kontrahenta:
/// sam numer nie wystarcza, bo dwóch dostawców może mieć fakturę „1/2026”.
/// </summary>
internal sealed class WpisyReczne(IReadOnlyList<WpisKpir> wpisy)
{
    public static async Task<WpisyReczne> WczytajAsync(IZdrowieKsiegiOdczyt odczyt, KontekstKontroli kontekst, CancellationToken cancellationToken) =>
        new(await odczyt.ReczneWpisyKpirAsync(new DateOnly(kontekst.Od.Year, 1, 1), new DateOnly(kontekst.Do.Year, 12, 31), cancellationToken).ConfigureAwait(false));

    public bool Ujmuja(DokumentDoKsiegowania dokument) => wpisy.Any(w =>
        (Ma(w, dokument.Numer) || Ma(w, dokument.NumerKsef)) && (dokument.Kontrahent is not { } k || Ma(w, k.Nip) || Ma(w, k.Nazwa)));

    private static bool Ma(WpisKpir wpis, string? tekst) => !string.IsNullOrWhiteSpace(tekst) && wpis.Teksty.Values.Any(v => string.Equals(v.Trim(), tekst.Trim(), StringComparison.OrdinalIgnoreCase));
}
