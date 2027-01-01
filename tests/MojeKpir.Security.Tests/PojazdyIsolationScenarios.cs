using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal static class PojazdIzolacja
{
    public const string Url = "/api/v1/pojazdy";

    public static readonly object Dane = new { numerRejestracyjny = "IZO123", marka = "Skoda", model = "Octavia", rodzaj = "osobowy", tytul = "firmowy", naped = "spalinowy_hybrydowy", dataOd = "2026-01-01" };

    public static readonly object Wpis = new { data = "2026-01-01", cel = "x", trasa = "A – B", km = 10, kierowca = "Jan" };

    public static async Task<Guid> UtworzAsync(IsolationContext context, string sciezka, object dane)
    {
        using var response = await context.Api.PostAsync(sciezka, dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }
}

/// <summary>Etap 10b: pojazd firmy B i jego ewidencja są dla firmy A nieodróżnialne od nieistniejących.</summary>
internal sealed class PojazdyIsolation : ITenantIsolationScenario
{
    private const string Baza = $"{Routes.Prefix}pojazdy/{{id:guid}}";

    public string Name => "pojazdy";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        Baza, $"{Baza}/sposob", $"{Baza}/vat-26", $"{Baza}/wycofaj", $"{Baza}/przywroc", $"{Baza}/rozliczenie", $"{Baza}/przebieg", $"{Baza}/przebieg/zamknij", $"{Baza}/przebieg/otworz", $"{Baza}/korekty-vat", $"{Baza}/leasing",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => [PojazdIzolacja.Url];

    public Task<Guid> SeedAsync(IsolationContext context) => PojazdIzolacja.UtworzAsync(context, PojazdIzolacja.Url, PojazdIzolacja.Dane);

    public IReadOnlyList<IsolationRequest> Requests(Guid id)
    {
        var url = $"{PojazdIzolacja.Url}/{id}";
        return
        [
            new(HttpMethod.Get, url),
            new(HttpMethod.Put, url, PojazdIzolacja.Dane),
            new(HttpMethod.Delete, url),
            new(HttpMethod.Post, $"{url}/sposob", new { od = "2026-01-01", sposob = "Mieszany" }),
            new(HttpMethod.Put, $"{url}/vat-26", new { data = "2026-01-02" }),
            new(HttpMethod.Post, $"{url}/wycofaj", new { data = "2026-01-02" }),
            new(HttpMethod.Post, $"{url}/przywroc"),
            new(HttpMethod.Get, $"{url}/rozliczenie?rok=2026"),
            new(HttpMethod.Get, $"{url}/przebieg?dataOd=2026-01-01&dataDo=2026-01-31"),
            new(HttpMethod.Post, $"{url}/przebieg", PojazdIzolacja.Wpis),
            new(HttpMethod.Post, $"{url}/przebieg/zamknij", new { rok = 2026, miesiac = 1, licznik = 1 }),
            new(HttpMethod.Post, $"{url}/przebieg/otworz", new { powod = "x" }),
            new(HttpMethod.Get, $"{url}/korekty-vat"),
            new(HttpMethod.Post, $"{url}/korekty-vat", new { miesiac = "2026-01" }),
            new(HttpMethod.Get, $"{url}/leasing"),
            new(HttpMethod.Put, $"{url}/leasing", new
            {
                numer = "L/1", finansujacy = "Leasing SA", dataOdbioru = "2026-01-01", wartoscNetto = "1000.00", oplataWstepna = "0", rata = "100.00", liczbaRat = 12, pierwszaRata = "2026-02-01",
                wykup = "0", stawkaVatProc = "23",
            }),
            new(HttpMethod.Delete, $"{url}/leasing"),
        ];
    }
}

/// <summary>Wpis ewidencji firmy B: ani przez jej pojazd, ani zmiana, ani usunięcie.</summary>
internal sealed class PrzejazdyIsolation : ITenantIsolationScenario
{
    private Guid _pojazd;

    public string Name => "pojazdy-przebieg";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}pojazdy/{{id:guid}}/przebieg/{{wpisId:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => [PojazdIzolacja.Url];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        _pojazd = await PojazdIzolacja.UtworzAsync(context, PojazdIzolacja.Url, PojazdIzolacja.Dane);
        using var sposob = await context.Api.PostAsync($"{PojazdIzolacja.Url}/{_pojazd}/sposob", new { od = "2026-01-01", sposob = "Wylaczny", podstawa = "ewidencja", licznik = 100 }, context.TokenB);
        sposob.StatusCode.ShouldBe(HttpStatusCode.OK, await sposob.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await PojazdIzolacja.UtworzAsync(context, $"{PojazdIzolacja.Url}/{_pojazd}/przebieg", PojazdIzolacja.Wpis);
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Put, $"{PojazdIzolacja.Url}/{_pojazd}/przebieg/{id}", PojazdIzolacja.Wpis),
        new(HttpMethod.Delete, $"{PojazdIzolacja.Url}/{_pojazd}/przebieg/{id}"),
    ];
}
