using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Tenancy;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

/// <summary>Strumień zdarzeń bezpieczeństwa (ADR-103): każda próba nadużycia daje jeden wpis i wzrost licznika, bez danych osobowych i sekretów.</summary>
public sealed class ZdarzeniaBezpieczenstwaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private List<LogEvent> Zdarzenia() => factory.LogSink.Events.Where(e => e.Properties.ContainsKey("Zdarzenie")).ToList();

    /// <summary>Zdarzenia dodane przez <paramref name="akcja"/> jako „nazwa/powód”.</summary>
    private async Task<List<string>> NoweAsync(Func<Task> akcja)
    {
        var przed = Zdarzenia().Count;
        await akcja();
        return Zdarzenia().Skip(przed).Select(e => $"{Tekst(e, "Zdarzenie")}/{Tekst(e, "Powod")}").ToList();
    }

    private static string Tekst(LogEvent e, string nazwa) => ((ScalarValue)e.Properties[nazwa]).Value!.ToString()!;

    [Fact]
    public async Task Proby_naduzycia_trafiaja_do_logu_i_licznika_bez_danych_osobowych_i_sekretow()
    {
        var liczniki = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var sluchacz = new MeterListener();
        sluchacz.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == ZdarzeniaBezpieczenstwa.Licznik)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        sluchacz.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                liczniki.Add($"{tag.Key}={tag.Value}");
            }
        });
        sluchacz.Start();

        var api = new AuthApi(factory);
        var email = AuthApi.NewEmail();
        var konto = await api.RegisterAndLoginAsync(email);
        var (firma, wlasciciel) = await api.CreateFirmAsync(konto.AccessToken);
        var obcy = await api.RegisterAndLoginAsync();
        var (_, czytelnik, _) = await api.AddMemberAsync(factory, wlasciciel, firma, "Viewer");
        const string zleHaslo = "zle-haslo-zdarzenia-789";
        const string zlyKlucz = "mkp_nieistniejacy_klucz_zdarzenia";

        (await NoweAsync(async () => (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/auth/login", string.Empty, new { email, password = zleHaslo })).ShouldBe(HttpStatusCode.Unauthorized)))
            .ShouldBe(["logowanie_nieudane/auth.invalid_credentials"]);
        (await NoweAsync(async () => (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/role", czytelnik, new { nazwa = "X", uprawnienia = new List<string>() })).ShouldBe(HttpStatusCode.Forbidden)))
            .ShouldBe(["odmowa_uprawnien/auth.brak_uprawnienia"]);
        (await NoweAsync(async () => (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/auth/switch-tenant", obcy.AccessToken, new { tenantId = firma })).ShouldBe(HttpStatusCode.Forbidden)))
            .ShouldBe(["obca_firma/tenant.brak_dostepu"]);

        using (var rotacja = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = obcy.RefreshToken }))
        {
            rotacja.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await NoweAsync(async () => (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/auth/refresh", string.Empty, new { refreshToken = obcy.RefreshToken })).ShouldBe(HttpStatusCode.Unauthorized)))
            .ShouldBe(["token_uzyty_ponownie/auth.refresh_reuse_detected", "sesja_odrzucona/auth.invalid_refresh_token"]);

        (await NoweAsync(async () =>
        {
            using var zadanie = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/account", UriKind.Relative));
            zadanie.Headers.Add("X-Api-Key", zlyKlucz);
            using var odpowiedz = await api.Client.SendAsync(zadanie, TestContext.Current.CancellationToken);
            odpowiedz.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        })).ShouldBe(["klucz_api_odrzucony/klucz_nieprawidlowy"]);

        var podrobiony = konto.AccessToken[..^8] + "AAAAAAAA";
        (await NoweAsync(async () => (await api.AccountStatusAsync(podrobiony)).ShouldBe(HttpStatusCode.Unauthorized)))
            .ShouldHaveSingleItem().ShouldStartWith("token_odrzucony/");

        (await NoweAsync(async () =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(new TenantId(firma), null);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Add(Rola.Utworz(new RolaId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "Obca", null, null, []).Value);
            await Should.ThrowAsync<CrossTenantWriteException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        })).ShouldBe(["naruszenie_izolacji/zapis_poza_firma"]);

        // Zwykła praca i wygasły token nie są zdarzeniem.
        (await NoweAsync(async () =>
        {
            (await api.AccountStatusAsync(wlasciciel)).ShouldBe(HttpStatusCode.OK);
            (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/account", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
            factory.TimeProvider.Advance(TimeSpan.FromHours(2));
            (await api.AccountStatusAsync(wlasciciel)).ShouldBe(HttpStatusCode.Unauthorized);
        })).ShouldBeEmpty();

        foreach (var nazwa in Zdarzenia().Select(e => Tekst(e, "Zdarzenie")).Distinct())
        {
            liczniki.ShouldContain("zdarzenie=" + nazwa);
        }

        var tresc = string.Join('\n', Zdarzenia().Select(e => e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture) + " " + string.Join(' ', e.Properties)));
        foreach (var zakazane in new[] { email, email.Split('@')[0], zleHaslo, zlyKlucz, podrobiony, obcy.RefreshToken, firma.ToString(), "127.0.0.1", "@" })
        {
            tresc.ShouldNotContain(zakazane);
        }
    }
}
