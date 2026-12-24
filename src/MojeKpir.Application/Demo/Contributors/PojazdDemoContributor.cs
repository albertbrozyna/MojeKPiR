using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Application.Demo.Contributors;

/// <summary>Samochód firmowy używany także prywatnie i jedno tankowanie rozliczane według jego zasad.</summary>
internal sealed class PojazdDemoContributor(IBusinessCalendar kalendarz) : IDemoDataContributor
{
    public string Name => "Pojazd";

    public int Order => 50;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var pojazd = await context.Api.PostAsync("/api/v1/pojazdy", new
        {
            numerRejestracyjny = "DEMO 001", marka = "Przykład", model = "Kombi", rodzaj = "osobowy", tytul = "firmowy", naped = "spalinowy_hybrydowy", emisjaCo2 = 120, dataOd = OkresDemo.PoczatekEwidencji(dzis),
        }, cancellationToken).ConfigureAwait(false);
        var zakup = await context.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = "DEMO/PALIWO/1", dataWystawienia = dzis, dataSprzedazy = dzis, dataWplywu = dzis,
            dostawca = new { nazwa = "[DEMO] Stacja paliw", nip = KontrahenciDemoContributor.FictionalNip(context.Random), kodKraju = "PL", adresL1 = "Przykładowa 100", adresL2 = "00-001 Warszawa" },
            pozycje = new[] { new { opis = "Benzyna", kategoria = "samochod_firmowy_mieszany", netto = "240.00", stawkaVat = "23", przypisanie = new { obiektId = pojazd, wydatek = "pojazd.eksploatacja" } } },
        }, cancellationToken).ConfigureAwait(false);
        await context.Api.PostAsync($"/api/v1/zakupy/{zakup}/zatwierdz", null, cancellationToken).ConfigureAwait(false);
    }
}
