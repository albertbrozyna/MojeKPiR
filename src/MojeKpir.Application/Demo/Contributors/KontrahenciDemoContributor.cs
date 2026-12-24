namespace MojeKpir.Application.Demo.Contributors;

/// <summary>Pola własne kontrahenta (definicje w danych) i fikcyjni kontrahenci z wartościami tych pól. NIP-y mają poprawną sumę kontrolną i prefiks 000 (nieprzydzielany urzędom).</summary>
internal sealed class KontrahenciDemoContributor : IDemoDataContributor
{
    public const string ItemKey = "kontrahenci.ids";

    private static readonly string[] Nazwy =
    [
        "Alfa Przykład", "Beta Wzór", "Gamma Demo", "Delta Testowa", "Epsilon Fikcja", "Zeta Ćwiczenia", "Eta Szkolenia", "Theta Próbka",
    ];

    private static readonly string[] Klasy = ["a", "b", "c"];

    private static readonly int[] Wagi = [6, 5, 7, 2, 3, 4, 5, 6, 7];

    public string Name => "Kontrahenci i pola własne";

    public int Order => 10;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        await Definicja(context, new
        {
            typEncji = "kontrahent", klucz = "klasa", etykieta = "Klasa klienta", typ = "choice", przeszukiwalne = true, grupa = "Handlowe",
            opcje = new { wartosci = new[] { new { wartosc = "a", etykieta = "Klasa A" }, new { wartosc = "b", etykieta = "Klasa B" }, new { wartosc = "c", etykieta = "Klasa C" } } },
        }, cancellationToken).ConfigureAwait(false);
        await Definicja(context, new { typEncji = "kontrahent", klucz = "limit", etykieta = "Limit kredytowy", typ = "money", grupa = "Handlowe" }, cancellationToken).ConfigureAwait(false);
        await Definicja(context, new { typEncji = "kontrahent", klucz = "umowa", etykieta = "Data umowy ramowej", typ = "date", grupa = "Handlowe" }, cancellationToken).ConfigureAwait(false);
        await Definicja(context, new { typEncji = "kontrahent", klucz = "opiekun", etykieta = "Opiekun handlowy", typ = "text", przeszukiwalne = true }, cancellationToken).ConfigureAwait(false);

        var ids = new List<Guid>();
        for (var i = 0; i < Nazwy.Length; i++)
        {
            var dane = new
            {
                rodzaj = "firma",
                rodzajIdentyfikatora = "nip",
                identyfikator = FictionalNip(context.Random),
                nazwa = $"[DEMO] {Nazwy[i]} Sp. z o.o.",
                kraj = "PL",
                adres = new
                {
                    ulica = "Przykładowa", nrBudynku = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL",
                },
                dostawca = CzyDostawca(i),
                odbiorca = !CzyDostawca(i),
                notatki = "Dane fikcyjne wygenerowane przez tryb demo.",
                polaWlasne = new
                {
                    klasa = Klasy[i % Klasy.Length],
                    limit = new { kwota = (1000 * (i + 1)).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".00", waluta = "PLN" },
                    umowa = new DateOnly(2026, 1 + (i % 12), 1 + i).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    opiekun = "Jan Przykładowy",
                },
            };
            ids.Add(await context.Api.PostAsync("/api/v1/kontrahenci", dane, cancellationToken).ConfigureAwait(false));
        }

        context.Items[ItemKey] = ids;
    }

    /// <summary>Co trzeci kontrahent demo jest dostawcą, pozostali kupują.</summary>
    internal static bool CzyDostawca(int numer) => numer % 3 == 0;

    private static Task<Guid> Definicja(DemoContext context, object body, CancellationToken ct) => context.Api.PostAsync("/api/v1/pola-wlasne/definicje", body, ct);

    /// <summary>NIP o poprawnej sumie kontrolnej, prefiks 000 (nie jest przydzielany) — jawnie fikcyjny.</summary>
    internal static string FictionalNip(Random random)
    {
        while (true)
        {
            var digits = new int[10];
            for (var i = 3; i < 9; i++)
            {
                digits[i] = random.Next(10);
            }

            var sum = 0;
            for (var i = 0; i < 9; i++)
            {
                sum += digits[i] * Wagi[i];
            }

            var control = sum % 11;
            if (control == 10)
            {
                continue;
            }

            digits[9] = control;
            return string.Concat(digits);
        }
    }
}
