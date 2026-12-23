using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 11a: cudzej noty ani wezwania nie można obejrzeć, wydrukować, wysłać ani anulować.</summary>
internal sealed class WindykacjaIsolation : ITenantIsolationScenario
{
    private const string Trasa = "windykacja/pisma/{id:guid}";
    private const string Url = "/api/v1/windykacja/pisma";
    private static readonly string[] Koncowki = ["", "/pdf", "/anuluj", "/wysylki", "/wysylki/propozycja", "/wyslij-email"];
    private static readonly string[] Typy = ["WZ"];

    public string Name => "windykacja";

    public IReadOnlyCollection<string> CoveredRoutes =>
        [.. Koncowki.Select(s => $"{Routes.Prefix}{Trasa}{s}")];

    public IReadOnlyList<string> ListPathsForLeakCheck => [Url];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var firma = await context.Api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Firma B", dataRozpoczeciaEwidencji = "2020-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, context.TokenB);
        firma.IsSuccessStatusCode.ShouldBeTrue();
        await RozrachunkiDane.UtworzAsync(context, "/api/v1/serie-numeracji", new { kod = "WZ", nazwa = "Wezwania", typyDokumentow = Typy, wzorzec = "WZ/{NR}/{RRRR}", reset = "roczny" });
        var r = await RozrachunkiDane.UtworzAsync(
            context, "/api/v1/rozrachunki", new { rodzaj = "Naleznosc", numer = "BO/WZ", kontrahentNazwa = "Obcy", dataDokumentu = "2020-01-02", termin = "2020-01-10", kwota = "100" });
        return await RozrachunkiDane.UtworzAsync(context, Url, new { rodzaj = "wezwanie", rozrachunki = new[] { r }, rodzajOdsetek = "brak" });
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"{Url}/{id}"),
        new(HttpMethod.Get, $"{Url}/{id}/pdf"),
        new(HttpMethod.Post, $"{Url}/{id}/anuluj", new { powod = "x" }),
        new(HttpMethod.Get, $"{Url}/{id}/wysylki"),
        new(HttpMethod.Get, $"{Url}/{id}/wysylki/propozycja"),
        new(HttpMethod.Post, $"{Url}/{id}/wyslij-email", new { adresy = "a@example.com", temat = "t", tresc = "t" }),
    ];
}
