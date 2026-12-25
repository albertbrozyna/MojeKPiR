using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Sprzątanie osieroconych plików (ADR-103): domyślnie tylko raport; kasowanie po włączeniu, z karencją i bezpiecznikiem.</summary>
public sealed class SprzatanieMagazynuTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Sciezka(Guid firma, string sha) => Path.Combine(factory.ZalacznikiDirectory, firma.ToString("N"), sha[..2], sha);

    private async Task<string> ObiektAsync(Guid firma, byte ziarno, int wiekDni)
    {
        var sha = ZalacznikiTestData.Sha([ziarno]);
        await factory.Services.GetRequiredService<IFileStorage>().PutAsync(new StorageKey(new TenantId(firma), sha), new MemoryStream([ziarno, 1, 2]), Ct);
        Postarz(Sciezka(firma, sha), wiekDni);
        return sha;
    }

    private void Postarz(string sciezka, int dni) => File.SetLastWriteTimeUtc(sciezka, factory.TimeProvider.GetUtcNow().UtcDateTime.AddDays(-dni));

    [Fact]
    public async Task Raport_niczego_nie_kasuje_a_kasowanie_usuwa_tylko_stare_osierocone_pliki_znanych_firm()
    {
        var api = new AuthApi(factory);
        var konto = await api.RegisterAndLoginAsync();
        var (firma, token) = await api.CreateFirmAsync(konto.AccessToken);
        var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, token);
        var pdf = ZalacznikiTestData.Pdf();
        var zalacznik = (await ZalacznikiTestData.UploadAsync(api, token, kontrahent, pdf)).GetProperty("id").GetGuid();
        var usunietyPdf = ZalacznikiTestData.Pdf(seed: 9);
        var wKoszu = (await ZalacznikiTestData.UploadAsync(api, token, kontrahent, usunietyPdf)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/zalaczniki/{wKoszu}", token)).ShouldBe(HttpStatusCode.NoContent);
        Postarz(Sciezka(firma, ZalacznikiTestData.Sha(pdf)), 400);
        Postarz(Sciezka(firma, ZalacznikiTestData.Sha(usunietyPdf)), 400);

        var stara = await ObiektAsync(firma, 1, 31);
        var swieza = await ObiektAsync(firma, 2, 29);
        var nieznana = Guid.CreateVersion7();
        var obca = await ObiektAsync(nieznana, 3, 400);
        var czesc = Path.Combine(factory.ZalacznikiDirectory, "_tmp", "przerwany.part");
        await File.WriteAllBytesAsync(czesc, [1], Ct);
        Postarz(czesc, 31);

        var opcje = factory.Services.GetRequiredService<IOptions<ZalacznikiOptions>>().Value.Sprzatanie;
        var sprzatanie = factory.Services.GetRequiredService<SprzatanieMagazynu>();

        opcje.Kasuj.ShouldBeFalse("kasowanie włącza dopiero operator");
        (await sprzatanie.RunOnceAsync(Ct)).ShouldBe(new WynikSprzatania(1, 3, 0, 1));
        File.Exists(Sciezka(firma, stara)).ShouldBeTrue();
        File.Exists(czesc).ShouldBeTrue();

        opcje.Kasuj = true;
        opcje.BezpiecznikNaFirme = 0;
        (await sprzatanie.RunOnceAsync(Ct)).Usuniete.ShouldBe(0);
        File.Exists(Sciezka(firma, stara)).ShouldBeTrue("bezpiecznik zatrzymuje kasowanie");

        opcje.BezpiecznikNaFirme = 1;
        (await sprzatanie.RunOnceAsync(Ct)).ShouldBe(new WynikSprzatania(1, 3, 1, 1));
        File.Exists(Sciezka(firma, stara)).ShouldBeFalse();
        File.Exists(czesc).ShouldBeFalse();
        File.Exists(Sciezka(firma, swieza)).ShouldBeTrue("karencja");
        File.Exists(Sciezka(nieznana, obca)).ShouldBeTrue("firma nieznana w bazie");
        File.Exists(Sciezka(firma, ZalacznikiTestData.Sha(usunietyPdf))).ShouldBeTrue("załącznik w koszu ma wersję");
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/zalaczniki/{zalacznik}/tresc", token)).ShouldBe(HttpStatusCode.OK);

        (await sprzatanie.RunOnceAsync(Ct)).ShouldBe(new WynikSprzatania(0, 0, 0, 1));
        var audyt = await api.GetJsonAsync("/api/v1/audyt", token);
        audyt.GetProperty("items").EnumerateArray().Single(e => e.GetProperty("action").GetString() == "zalaczniki.sprzatanie")
            .GetProperty("resourceId").GetString().ShouldBe("1");
    }
}
