using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 05a-2: faktura firmy B jest dla firmy A nieodróżnialna od nieistniejącej (odczyt, historia, metadane, zmiana, usunięcie, wystawienie).</summary>
internal sealed class FakturyIsolation : ITenantIsolationScenario
{
    private static readonly object Dane = new
    {
        dataWystawienia = "2026-12-18",
        dataSprzedazy = "2026-12-18",
        nabywca = new { nazwa = "Klient", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
        pozycje = new object[] { new { nazwa = "Usługa", ilosc = "1", cenaJednostkowa = "100.00", stawkaVat = "23" } },
    };

    public string Name => "faktury";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}faktury/{{id:guid}}",
        $"{Routes.Prefix}faktury/{{id:guid}}/wystaw",
        $"{Routes.Prefix}faktury/{{id:guid}}/historia",
        $"{Routes.Prefix}faktury/{{id:guid}}/korekty",
        $"{Routes.Prefix}faktury/{{id:guid}}/zamowienie",
        $"{Routes.Prefix}faktury/{{id:guid}}/zaliczki",
        $"{Routes.Prefix}faktury/{{id:guid}}/rozliczenie",
        $"{Routes.Prefix}faktury/{{id:guid}}/faktura",
        $"{Routes.Prefix}faktury/{{id:guid}}/pdf",
        $"{Routes.Prefix}faktury/{{id:guid}}/ksef",
        $"{Routes.Prefix}faktury/{{id:guid}}/ksef/xml",
        $"{Routes.Prefix}faktury/{{id:guid}}/ksef/wyslij",
        $"{Routes.Prefix}faktury/{{id:guid}}/ksef/offline",
        $"{Routes.Prefix}faktury/{{id:guid}}/ksef/wystaw-offline",
        $"{Routes.Prefix}faktury/{{id:guid}}/wizualizacja-ksef",
        $"{Routes.Prefix}faktury/{{id:guid}}/wysylki",
        $"{Routes.Prefix}faktury/{{id:guid}}/wysylki/propozycja",
        $"{Routes.Prefix}faktury/{{id:guid}}/wyslij-email",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/faktury"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/faktury", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/faktury/{id}"),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/historia"),
        new(HttpMethod.Get, $"/api/v1/faktury/metadane-formularza?id={id}"),
        new(HttpMethod.Put, $"/api/v1/faktury/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/faktury/{id}"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/wystaw"),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/korekty"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/korekty", new { przyczyna = "pomylka", opis = "Obca firma" }),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/zamowienie"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/zaliczki"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/rozliczenie"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/faktura"),
        new(HttpMethod.Post, $"/api/v1/faktury/przelicz?id={id}", Dane),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/pdf"),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/ksef"),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/ksef/xml"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/ksef/wyslij"),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/ksef/offline"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/ksef/wystaw-offline", new { tryb = "Offline24", uzasadnienie = "Obca firma" }),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/wizualizacja-ksef"),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/wysylki"),
        new(HttpMethod.Get, $"/api/v1/faktury/{id}/wysylki/propozycja"),
        new(HttpMethod.Post, $"/api/v1/faktury/{id}/wyslij-email", new { adresy = "x@example.com", temat = "T", tresc = "T" }),
    ];
}
