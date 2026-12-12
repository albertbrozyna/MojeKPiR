namespace MojeKpir.Application.Demo.Contributors;

/// <summary>
/// Pola własne pozycji katalogu (definicje w danych) i syntetyczne pozycje (towary i usługi, przedrostek [DEMO]). Stawka VAT jest celowo pomijana:
/// klucze stawek pochodzą z reguł (<c>vat.stawki</c>), które mogą być niezweryfikowane — demo nie zakłada żadnej stawki.
/// </summary>
internal sealed class KatalogDemoContributor : IDemoDataContributor
{
    public const string ItemKey = "katalog.ids";

    private static readonly (string Nazwa, string Jednostka, decimal Cena, bool Usluga)[] Pozycje =
    [
        ("Zeszyt A5 w kratkę", "szt", 6.50m, false),
        ("Długopis żelowy niebieski", "szt", 3.20m, false),
        ("Papier ksero A4 (ryza)", "opak", 21.90m, false),
        ("Teczka kartonowa", "szt", 2.40m, false),
        ("Segregator A4", "szt", 8.90m, false),
        ("Konsultacja godzinowa", "godz", 150.00m, true),
        ("Projekt graficzny - logo", "usl", 1200.00m, true),
        ("Obsługa serwisowa (miesiąc)", "mies", 399.00m, true),
    ];

    public string Name => "Katalog towarów i usług";

    public int Order => 12;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        await context.Api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "pozycja-katalogu", klucz = "producent", etykieta = "Producent", typ = "text", przeszukiwalne = true, grupa = "Handlowe" }, cancellationToken).ConfigureAwait(false);
        await context.Api.PostAsync(
            "/api/v1/pola-wlasne/definicje",
            new
            {
                typEncji = "pozycja-katalogu", klucz = "kategoria", etykieta = "Kategoria", typ = "choice", przeszukiwalne = true, grupa = "Handlowe",
                opcje = new { wartosci = new[] { new { wartosc = "biuro", etykieta = "Biuro" }, new { wartosc = "uslugi", etykieta = "Usługi" } } },
            },
            cancellationToken).ConfigureAwait(false);

        var ids = new List<Guid>();
        for (var i = 0; i < Pozycje.Length; i++)
        {
            var (nazwa, jednostka, cena, usluga) = Pozycje[i];
            var dane = new
            {
                kod = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DEMO-{i + 1:000}"),
                nazwa = $"[DEMO] {nazwa}",
                rodzaj = usluga ? "usluga" : "towar",
                jednostka,
                cenaNetto = cena.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                waluta = "PLN",
                opis = "Pozycja fikcyjna wygenerowana przez tryb demo.",
                polaWlasne = new { producent = "Demo Producent", kategoria = usluga ? "uslugi" : "biuro" },
            };
            ids.Add(await context.Api.PostAsync("/api/v1/katalog", dane, cancellationToken).ConfigureAwait(false));
        }

        context.Items[ItemKey] = ids;
        if (await context.Api.PostCountAsync("/api/v1/raporty/katalog.lista/wykonaj", "wiersze", cancellationToken).ConfigureAwait(false) == 0)
        {
            throw new DemoSeedException("Raport katalog.lista nie zwrócił danych demo.");
        }
    }
}
