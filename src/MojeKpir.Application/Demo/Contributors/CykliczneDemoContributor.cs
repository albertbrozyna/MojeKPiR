using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Kalendarz;

namespace MojeKpir.Application.Demo.Contributors;

/// <summary>Faktury cykliczne firmy demo: działający abonament miesięczny (powstają szkice) i kwartalny przegląd, który czeka na uruchomienie.</summary>
internal sealed class CykliczneDemoContributor(IBusinessCalendar kalendarz) : IDemoDataContributor
{
    private const string Trasa = "/api/v1/faktury-cykliczne";

    public string Name => "Faktury cykliczne";

    public int Order => 45;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        if (!context.Items.TryGetValue(KontrahenciDemoContributor.ItemKey, out var raw) || raw is not List<Guid> kontrahenci)
        {
            throw new DemoSeedException("Faktury cykliczne demo wymagają kontrahentów demo.");
        }

        var odbiorcy = kontrahenci.Where((_, i) => !KontrahenciDemoContributor.CzyDostawca(i)).ToList();
        var dzis = kalendarz.Today();
        var nastepny = new DateOnly(dzis.Year, dzis.Month, 1).AddMonths(1);
        var abonament = await context.Api.PostAsync(
            Trasa,
            Dane("Opieka nad stroną — abonament", odbiorcy[0], CzestotliwoscFaktur.Miesiac, nastepny, 31, "Opieka nad stroną internetową — {miesiac} {rok}", "mies", "350.00"), cancellationToken).ConfigureAwait(false);
        await context.Api.PostAsync($"{Trasa}/{abonament}/uruchom", null, cancellationToken).ConfigureAwait(false);
        await context.Api.PostAsync(
            Trasa, Dane("Przegląd kwartalny", odbiorcy[1 % odbiorcy.Count], CzestotliwoscFaktur.Kwartal, nastepny, 10, "Przegląd serwisowy za okres {okres}", "usl", "900.00"), cancellationToken)
            .ConfigureAwait(false);
    }

    private static object Dane(string nazwa, Guid kontrahent, CzestotliwoscFaktur czestotliwosc, DateOnly poczatek, int dzien, string pozycja, string jednostka, string cena) => new
    {
        nazwa, kontrahentId = kontrahent, czestotliwosc = czestotliwosc.ToString(), co = 1, dataPoczatku = poczatek, dzienMiesiaca = dzien, przesuniecie = nameof(PrzesuniecieNaDzienRoboczy.Poprzedni),
        dniPlatnosci = 14, mechanizmPodzielonejPlatnosci = false,
        pozycje = new[] { new { nazwa = pozycja, jednostka, ilosc = "1", cenaJednostkowa = cena, stawkaVat = "23" } },
    };
}
