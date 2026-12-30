using MojeKpir.Application.Ksef;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Wspólne pobranie wysyłek KSeF z okresu (po dacie wystawienia faktury) dla sekcji faktur i UPO.</summary>
internal static class KsefWspolne
{
    private const int Strona = 200;
    private const int MaksWysylek = 50_000;

    public static async Task<IReadOnlyList<WysylkaKsef>> WysylkiAsync(IKsefRepository ksef, DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ksef);
        var wynik = new List<WysylkaKsef>();
        for (var przesuniecie = 0; przesuniecie < MaksWysylek; przesuniecie += Strona)
        {
            var strona = await ksef.SzukajAsync(new KryteriaWysylekKsef(null, null, przesuniecie, Strona), cancellationToken).ConfigureAwait(false);
            wynik.AddRange(strona.Take(Strona).Where(w => w.DataWystawienia >= od && w.DataWystawienia <= @do));
            if (strona.Count <= Strona)
            {
                return [.. wynik.OrderBy(w => w.DataWystawienia).ThenBy(w => w.NumerFaktury, StringComparer.Ordinal)];
            }
        }

        throw new InvalidOperationException("Liczba wysyłek KSeF przekracza limit pakietu — skróć okres.");
    }

    public static string Sciezka(string katalog, WysylkaKsef w, string rozszerzenie) =>
        $"{katalog}/{w.DataWystawienia:yyyyMMdd}-{ComplianceNames.Safe(w.NumerFaktury, 50)}-{w.Id.Value.ToString("N")[..8]}.{rozszerzenie}";
}
