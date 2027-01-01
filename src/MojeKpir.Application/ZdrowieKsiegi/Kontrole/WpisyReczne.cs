using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Ryczalt;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Ręczne zapisy w księdze i ewidencji przychodów, którymi ktoś mógł ująć dokument sam. Zapis księgi pasuje, gdy ma numer dokumentu (własny albo z KSeF) i tego samego
/// kontrahenta: sam numer nie wystarcza, bo dwóch dostawców może mieć fakturę „1/2026”. W ewidencji są tylko własne faktury, więc brak NIP nabywcy nie przeszkadza.
/// </summary>
internal sealed class WpisyReczne(IReadOnlyList<WpisKpir> ksiega, IReadOnlyList<WpisEwidencji> ewidencja)
{
    public static async Task<WpisyReczne> WczytajAsync(IZdrowieKsiegiOdczyt odczyt, KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        var (od, doDnia) = (new DateOnly(kontekst.Od.Year, 1, 1), new DateOnly(kontekst.Do.Year, 12, 31));
        return new(
            await odczyt.ReczneWpisyKpirAsync(od, doDnia, cancellationToken).ConfigureAwait(false), await odczyt.ReczneWpisyEwidencjiAsync(od, doDnia, cancellationToken).ConfigureAwait(false));
    }

    public bool Ujmuja(DokumentDoKsiegowania dokument) =>
        ksiega.Any(w => (Ma(w, dokument.Numer) || Ma(w, dokument.NumerKsef)) && (dokument.Kontrahent is not { } k || Ma(w, k.Nip) || Ma(w, k.Nazwa)))
        || (dokument.Kierunek == KierunekDokumentu.Sprzedaz && ewidencja.Any(w =>
            (Rowne(w.NumerDowodu, dokument.Numer) || Rowne(w.NumerKsef, dokument.NumerKsef))
            && (w.IdentyfikatorKontrahenta is null || dokument.Kontrahent?.Nip is null || Rowne(w.IdentyfikatorKontrahenta, dokument.Kontrahent.Nip))));

    private static bool Ma(WpisKpir wpis, string? tekst) => wpis.Teksty.Values.Any(v => Rowne(v, tekst));

    private static bool Rowne(string? a, string? b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
