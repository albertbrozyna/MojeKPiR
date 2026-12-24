using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Application.Demo.Contributors;

/// <summary>Miesiące, na które dostawcy demo tworzą dokumenty: bieżący i do pięciu poprzednich tego samego roku księgowego.</summary>
internal static class OkresDemo
{
    private const int MiesiecyWstecz = 5;

    /// <summary>Początek ewidencji firmy demo: 1 stycznia roku, w którym leży najstarszy pokazywany miesiąc, nie wcześniej niż rok, od którego program zna przepisy.</summary>
    public static DateOnly PoczatekEwidencji(DateOnly dzis)
    {
        var najstarszy = dzis.AddMonths(-MiesiecyWstecz);
        return new DateOnly(Math.Max(najstarszy.Year, 2026), 1, 1);
    }

    /// <summary>Pierwsze dni kolejnych miesięcy, od najstarszego.</summary>
    public static IEnumerable<DateOnly> Miesiace(DateOnly dzis)
    {
        var biezacy = new DateOnly(dzis.Year, dzis.Month, 1);
        return Enumerable.Range(0, MiesiecyWstecz + 1).Select(i => biezacy.AddMonths(i - MiesiecyWstecz)).Where(m => m >= PoczatekEwidencji(dzis));
    }
}

/// <summary>Dane firmy demo (fikcyjne), forma opodatkowania, VAT, rachunek bankowy, serie numeracji i ustawienia ZUS — bez nich nie da się wystawić faktury ani niczego policzyć.</summary>
internal sealed class FirmaDemoContributor(IBusinessCalendar kalendarz) : IDemoDataContributor
{
    private static readonly string[] Faktury = ["FV"];
    private static readonly string[] Korekty = ["KOR"];

    public string Name => "Firma i ustawienia";

    public int Order => 5;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        var od = OkresDemo.PoczatekEwidencji(kalendarz.Today());
        await context.Api.PutAsync("/api/v1/firma", new
        {
            nip = KontrahenciDemoContributor.FictionalNip(context.Random),
            nazwaPelna = "[DEMO] Przykładowa Firma Anna Przykładowa",
            nazwaSkrocona = "[DEMO] Przykładowa Firma",
            email = "firma@demo.mojekpir.example",
            adresSiedziby = new { ulica = "Wzorcowa", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
            dataRozpoczeciaDzialalnosci = od,
            dataRozpoczeciaEwidencji = od,
        }, cancellationToken).ConfigureAwait(false);

        foreach (var (rodzaj, wartosc) in new[]
                 {
                     ("forma-opodatkowania", "Skala"), ("status-vat", "CzynnyPodatnik"), ("okres-vat", "Miesieczny"), ("okres-zaliczek-pit", "Miesieczny"),
                 })
        {
            await context.Api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{rodzaj}", new { odDnia = od, wartosc }, cancellationToken).ConfigureAwait(false);
        }

        await context.Api.PostAsync("/api/v1/firma/rachunki", new { iban = FikcyjnyIban(context.Random), nazwaBanku = "[DEMO] Bank Przykładowy", waluta = "PLN", domyslny = true, rachunekVat = false }, cancellationToken)
            .ConfigureAwait(false);
        await context.Api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = Faktury, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, cancellationToken).ConfigureAwait(false);
        await context.Api.PostAsync("/api/v1/serie-numeracji", new { kod = "KOR", nazwa = "Korekty", typyDokumentow = Korekty, wzorzec = "KOR/{NR}/{RRRR}", reset = "roczny" }, cancellationToken).ConfigureAwait(false);
        await context.Api.PostAsync("/api/v1/zus/ustawienia", new { obowiazujeOd = od }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Numer z poprawną sumą kontrolną i numerem rozliczeniowym banku z samych zer, którego nie ma żaden bank.</summary>
    private static string FikcyjnyIban(Random random)
    {
        var bban = new string('0', 8) + string.Concat(Enumerable.Range(0, 16).Select(_ => random.Next(10)));
        var reszta = (bban + "252100").Aggregate(0, (r, c) => ((r * 10) + (c - '0')) % 97);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"PL{98 - reszta:00}{bban}");
    }
}
