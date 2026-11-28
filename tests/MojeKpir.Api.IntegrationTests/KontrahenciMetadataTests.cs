using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class KontrahenciMetadataTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly KontrahentDane Poprawne = new(
        RodzajKontrahenta.Firma, RodzajIdentyfikatora.Nip, "5260250274", null, "ACME", null, "PL", null, null, true, false, 14, null);

    private async Task<(AuthApi Api, string Owner, string Viewer)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        return (api, token, viewer.AccessToken);
    }

    [Fact]
    public async Task Metadane_authz_nowy_i_istniejacy_zasob_oraz_uprawnienia()
    {
        var (api, owner, viewer) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci/metadane-formularza", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kontrahenci/metadane-formularza?id={Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);

        var nowy = await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", owner);
        var pola = nowy.GetProperty("pola").EnumerateArray().ToList();
        pola.Select(p => p.GetProperty("name").GetString()).ShouldContain("nazwa");
        pola.Select(p => p.GetProperty("order").GetInt32()).ShouldBe(pola.Select(p => p.GetProperty("order").GetInt32()).Order());
        pola.All(p => p.GetProperty("editable").GetBoolean()).ShouldBeTrue();

        var viewerPola = (await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", viewer)).GetProperty("pola").EnumerateArray();
        viewerPola.All(p => !p.GetProperty("editable").GetBoolean()).ShouldBeTrue();

        using var created = await api.PostAsync("/api/v1/kontrahenci", new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5260250274", nazwa = "ACME", kraj = "PL", dostawca = true, odbiorca = false }, owner);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        var zarchiwizowany = (await api.GetJsonAsync($"/api/v1/kontrahenci/metadane-formularza?id={id}", owner)).GetProperty("pola").EnumerateArray();
        zarchiwizowany.All(p => !p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
    }

    [Fact]
    public async Task Metadane_listy_sortowania_zgodne_z_whitelista_zapytania()
    {
        var (api, owner, _) = await SetupAsync();
        var meta = await api.GetJsonAsync("/api/v1/kontrahenci/metadane-listy", owner);

        var sorts = meta.GetProperty("sorts").EnumerateArray().Select(s => s.GetString()!).ToList();
        sorts.ShouldBe(["nazwa", "utworzono"]);
        foreach (var sort in sorts)
        {
            (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kontrahenci?sort={sort}", owner)).ShouldBe(HttpStatusCode.OK);
        }

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?sort=nieznane", owner)).ShouldBe(HttpStatusCode.BadRequest);
        var sortowalne = meta.GetProperty("columns").EnumerateArray().Where(c => c.GetProperty("sortable").GetBoolean()).ToList();
        sortowalne.Select(c => c.GetProperty("sortKey").GetString()).ShouldBe(sorts, ignoreOrder: true);
        meta.GetProperty("filters").EnumerateArray().Select(f => f.GetProperty("name").GetString()).ShouldContain("q");
    }

    [Fact]
    public async Task Metadane_sa_spojne_z_walidatorem_dla_pol_prostych()
    {
        var (api, owner, _) = await SetupAsync();
        var pola = (await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", owner)).GetProperty("pola").EnumerateArray()
            .ToDictionary(p => p.GetProperty("name").GetString()!);
        var walidator = new KontrahentDaneValidator();

        bool Poprawna(KontrahentDane d) => walidator.Validate(d).IsValid;
        Poprawna(Poprawne).ShouldBeTrue();

        // Nazwa: wymagana + maxLength z metadanych.
        pola["nazwa"].GetProperty("required").GetBoolean().ShouldBeTrue();
        var max = pola["nazwa"].GetProperty("maxLength").GetInt32();
        Poprawna(Poprawne with { Nazwa = new string('a', max) }).ShouldBeTrue();
        Poprawna(Poprawne with { Nazwa = new string('a', max + 1) }).ShouldBeFalse();
        Poprawna(Poprawne with { Nazwa = string.Empty }).ShouldBeFalse();

        // Pozostałe pola tekstowe: długość maksymalna z metadanych = granica walidatora.
        var maxTelefon = pola["telefon"].GetProperty("maxLength").GetInt32();
        Poprawna(Poprawne with { Telefon = new string('1', maxTelefon) }).ShouldBeTrue();
        Poprawna(Poprawne with { Telefon = new string('1', maxTelefon + 1) }).ShouldBeFalse();
        var maxNotatki = pola["notatki"].GetProperty("maxLength").GetInt32();
        Poprawna(Poprawne with { Notatki = new string('n', maxNotatki) }).ShouldBeTrue();
        Poprawna(Poprawne with { Notatki = new string('n', maxNotatki + 1) }).ShouldBeFalse();
        var maxEmail = pola["email"].GetProperty("maxLength").GetInt32();
        Poprawna(Poprawne with { Email = new string('a', maxEmail - 10) + "@example.pl" }).ShouldBeFalse();
    }
}
