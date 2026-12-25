using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 24: cudzego harmonogramu faktur nie można obejrzeć, zmienić, uruchomić, wstrzymać ani włączyć mu automatu.</summary>
internal sealed class CykliczneIsolation : ITenantIsolationScenario
{
    private const string Url = "/api/v1/faktury-cykliczne";
    private const string Trasa = "faktury-cykliczne/{id:guid}";
    private const string Termin = "2027-01-15";

    public string Name => "faktury-cykliczne";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}{Trasa}", $"{Routes.Prefix}{Trasa}/terminy", $"{Routes.Prefix}{Trasa}/historia", $"{Routes.Prefix}{Trasa}/uruchom", $"{Routes.Prefix}{Trasa}/wstrzymaj",
        $"{Routes.Prefix}{Trasa}/wznow", $"{Routes.Prefix}{Trasa}/przygotuj", $"{Routes.Prefix}{Trasa}/terminy/{{termin}}/pomin", $"{Routes.Prefix}{Trasa}/automat",
        $"{Routes.Prefix}faktury-cykliczne/z-faktury/{{fakturaId:guid}}",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => [Url];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var api = context.Api;
        using var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nip = "5260250274", nazwaPelna = "Firma B", dataRozpoczeciaEwidencji = "2026-01-01" }, context.TokenB);
        firma.EnsureSuccessStatusCode();
        using var kontrahent = await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient B", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, context.TokenB);
        kontrahent.EnsureSuccessStatusCode();
        var id = (await api.GetJsonAsync("/api/v1/kontrahenci", context.TokenB)).GetProperty("items").EnumerateArray().First(k => k.GetProperty("nazwa").GetString() == "Klient B").GetProperty("id").GetGuid();
        using var harmonogram = await api.PostAsync(Url, Dane(id), context.TokenB);
        harmonogram.EnsureSuccessStatusCode();
        return (await api.GetJsonAsync(Url, context.TokenB)).GetProperty("items").EnumerateArray().First().GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"{Url}/{id}"),
        new(HttpMethod.Put, $"{Url}/{id}", Dane(id)),
        new(HttpMethod.Delete, $"{Url}/{id}"),
        new(HttpMethod.Get, $"{Url}/{id}/terminy"),
        new(HttpMethod.Get, $"{Url}/{id}/historia"),
        new(HttpMethod.Post, $"{Url}/{id}/uruchom"),
        new(HttpMethod.Post, $"{Url}/{id}/wstrzymaj"),
        new(HttpMethod.Post, $"{Url}/{id}/wznow", new { zalegle = true }),
        new(HttpMethod.Post, $"{Url}/{id}/przygotuj"),
        new(HttpMethod.Post, $"{Url}/{id}/terminy/{Termin}/pomin"),
        new(HttpMethod.Delete, $"{Url}/{id}/terminy/{Termin}/pomin"),
        new(HttpMethod.Post, $"{Url}/{id}/automat", new { tryb = "Wystaw", odcisk = "x" }),
        new(HttpMethod.Delete, $"{Url}/{id}/automat"),
        new(HttpMethod.Get, $"{Url}/z-faktury/{id}"),
    ];

    private static object Dane(Guid kontrahent) => new
    {
        nazwa = "Harmonogram B", kontrahentId = kontrahent, czestotliwosc = "Miesiac", dataPoczatku = Termin, mechanizmPodzielonejPlatnosci = false,
        pozycje = new[] { new { nazwa = "Usługa", ilosc = "1", cenaJednostkowa = "10", stawkaVat = "23" } },
    };
}
