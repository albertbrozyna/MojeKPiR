using System.Globalization;
using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Application.Demo.Contributors;

/// <summary>
/// Pół roku pracy firmy demo: faktury, zakupy i zapłaty. Część faktur jest opłacona, część czeka, a część jest po terminie; na końcu zostaje szkic do wystawienia.
/// Zapisy w księdze i rozrachunki powstają tak jak u każdej firmy — ze zdarzeń wystawienia i zatwierdzenia.
/// </summary>
internal sealed class DokumentyDemoContributor(IBusinessCalendar kalendarz) : IDemoDataContributor
{
    private const string StawkaVat = "23";
    private const int TerminDni = 14;

    private static readonly (string Nazwa, string Jednostka, int Ilosc, int Cena)[] Uslugi =
    [
        ("Projekt strony internetowej", "usl", 1, 4200), ("Konsultacje", "godz", 12, 150), ("Obsługa serwisowa", "mies", 1, 1800),
        ("Projekt graficzny", "usl", 1, 2600), ("Szkolenie z obsługi programu", "godz", 6, 200),
    ];

    private static readonly (string Opis, string Kategoria, int Netto, int Dzien)[] Koszty =
    [
        ("Czynsz za biuro", "czynsz_media", 900, 3), ("Internet i telefon", "telefon_internet", 120, 8), ("Usługi księgowe", "uslugi_obce", 250, 10), ("Papier i tonery", "towary_materialy", 180, 15),
    ];

    private static readonly int[] DniFaktur = [5, 12, 20];

    public string Name => "Faktury, zakupy i zapłaty";

    public int Order => 40;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        if (!context.Items.TryGetValue(KontrahenciDemoContributor.ItemKey, out var raw) || raw is not List<Guid> kontrahenci)
        {
            throw new DemoSeedException("Dokumenty demo wymagają kontrahentów demo.");
        }

        var odbiorcy = kontrahenci.Where((_, i) => !KontrahenciDemoContributor.CzyDostawca(i)).ToList();
        var dostawcy = kontrahenci.Where((_, i) => KontrahenciDemoContributor.CzyDostawca(i)).ToList();
        var dzis = kalendarz.Today();
        var miesiace = OkresDemo.Miesiace(dzis).ToList();
        var zaplaty = new List<object>();
        var numer = 0;
        foreach (var (miesiac, m) in miesiace.Select((x, i) => (x, i)))
        {
            foreach (var dzien in DniFaktur.Select(d => miesiac.AddDays(d - 1)).Where(d => d <= dzis))
            {
                var usluga = Uslugi[numer % Uslugi.Length];
                var odbiorca = odbiorcy[numer % odbiorcy.Count];
                await FakturaAsync(context, odbiorca, usluga, dzien, wystaw: true, cancellationToken).ConfigureAwait(false);

                // Co piąty klient nie płaci: pulpit i windykacja mają co pokazać.
                if (numer % 5 != 4 && dzien.AddDays(TerminDni - 2) <= dzis)
                {
                    zaplaty.Add(Zaplata("Wplyw", dzien.AddDays(TerminDni - 2), usluga.Ilosc * usluga.Cena, odbiorca, "Zapłata za fakturę"));
                }

                numer++;
            }

            foreach (var ((opis, kategoria, netto, dzien), k) in Koszty.Select((x, i) => (x, i)).Where(x => miesiac.AddDays(x.x.Dzien - 1) <= dzis))
            {
                var data = miesiac.AddDays(dzien - 1);
                var dostawca = dostawcy[k % dostawcy.Count];
                var id = await context.Api.PostAsync("/api/v1/zakupy", new
                {
                    numerObcy = string.Create(CultureInfo.InvariantCulture, $"DEMO/{k + 1}/{data:MM}/{data:yyyy}"), dataWystawienia = data, dataSprzedazy = data, dataWplywu = data, terminPlatnosci = data.AddDays(TerminDni),
                    kontrahentId = dostawca, pozycje = new[] { new { opis, kategoria, netto = Kwota(netto), stawkaVat = StawkaVat } },
                }, cancellationToken).ConfigureAwait(false);
                await context.Api.PostAsync($"/api/v1/zakupy/{id}/zatwierdz", null, cancellationToken).ConfigureAwait(false);
                if (m < miesiace.Count - 1 && data.AddDays(7) <= dzis)
                {
                    zaplaty.Add(Zaplata("Wydatek", data.AddDays(7), netto, dostawca, opis));
                }
            }
        }

        await FakturaAsync(context, odbiorcy[0], Uslugi[1], dzis, wystaw: false, cancellationToken).ConfigureAwait(false);

        // Rozrachunki powstają w tle; tu muszą być gotowe, żeby zapłaty miały się z czym rozliczyć.
        await context.Api.PostAsync("/api/v1/rozrachunki/uzupelnij", new { od = miesiace[0], @do = dzis }, cancellationToken).ConfigureAwait(false);
        foreach (var zaplata in zaplaty)
        {
            await context.Api.PostAsync("/api/v1/platnosci", zaplata, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task FakturaAsync(DemoContext context, Guid odbiorca, (string Nazwa, string Jednostka, int Ilosc, int Cena) usluga, DateOnly data, bool wystaw, CancellationToken ct)
    {
        var id = await context.Api.PostAsync("/api/v1/faktury", new
        {
            dataWystawienia = data, dataSprzedazy = data, kontrahentId = odbiorca, terminPlatnosci = data.AddDays(TerminDni),
            pozycje = new[] { new { nazwa = usluga.Nazwa, jednostka = usluga.Jednostka, ilosc = Kwota(usluga.Ilosc), cenaJednostkowa = Kwota(usluga.Cena), stawkaVat = StawkaVat } },
        }, ct).ConfigureAwait(false);
        if (wystaw)
        {
            await context.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, ct).ConfigureAwait(false);
        }
    }

    private static object Zaplata(string kierunek, DateOnly data, int netto, Guid kontrahent, string opis) => new
    {
        kierunek, data, kwota = Kwota(netto + (netto * 23m / 100m)), waluta = "PLN", forma = "przelew", kontrahentId = kontrahent, opis = "[DEMO] " + opis, automatycznie = true,
    };

    private static string Kwota(decimal kwota) => kwota.ToString("0.00", CultureInfo.InvariantCulture);
}
