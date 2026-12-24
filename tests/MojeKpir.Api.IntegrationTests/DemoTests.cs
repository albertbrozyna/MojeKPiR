using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Demo;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

internal sealed class FakeDemoEnvironment(bool production) : IDemoEnvironment
{
    public bool IsProduction { get; } = production;
}

internal sealed class FakeDemoState(DemoInspection inspection) : IDemoStateStore
{
    public Task<DemoInspection> InspectAsync(string ownerEmail, CancellationToken cancellationToken) => Task.FromResult(inspection);

    public Task MarkSeededAsync(string ownerEmail, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Cały przebieg demo na jednej bazie: utworzenie, uwierzytelnienie, idempotencja, izolacja od innej firmy.</summary>
public sealed class DemoSeedTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Demo_tworzy_dane_jest_idempotentne_i_izolowane_od_innych_firm()
    {
        var ct = TestContext.Current.CancellationToken;
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        using var scope = factory.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DemoSeeder>();

        var result = await seeder.RunAsync(factory.CreateClient, ct);
        result.Status.ShouldBe(DemoSeedStatus.Created, result.Message);
        result.OwnerPassword.ShouldNotBeNullOrEmpty();
        result.TenantId.ShouldNotBeNull();

        // Konto demo loguje się wydrukowanym hasłem; firma jest oznaczona jako demo; dane z kontrahentami, polami własnymi, załącznikami i dostosowaniem akcji.
        var api = new AuthApi(factory);
        var login = await api.LoginAsync(result.OwnerEmail!, result.OwnerPassword!);
        var demo = await api.SwitchAsync(login.AccessToken, result.TenantId!.Value);
        var kontrahenci = (await api.GetJsonAsync("/api/v1/kontrahenci", demo)).GetProperty("items");
        kontrahenci.GetArrayLength().ShouldBeGreaterThanOrEqualTo(8);
        foreach (var k in kontrahenci.EnumerateArray())
        {
            k.GetProperty("nazwa").GetString()!.ShouldStartWith("[DEMO]");
            k.GetProperty("polaWlasne").GetProperty("klasa").GetString().ShouldNotBeNullOrEmpty();
        }

        var pierwszy = kontrahenci[0].GetProperty("id").GetGuid();
        (await api.GetJsonAsync("/api/v1/zalaczniki", demo)).GetProperty("items").GetArrayLength().ShouldBe(2);
        (await api.GetJsonAsync("/api/v1/akcje/dostosowania", demo)).GetArrayLength().ShouldBeGreaterThanOrEqualTo(1);

        // Firma demo pokazuje pełny obieg: wystawione faktury i szkic, zatwierdzone koszty, zapłaty rozliczone z rozrachunkami, zapisy w księdze.
        await factory.DrainOutboxAsync();
        var faktury = (await api.GetJsonAsync("/api/v1/faktury?rozmiarStrony=100", demo)).GetProperty("items").EnumerateArray().Select(f => f.GetProperty("status").GetString()).ToList();
        faktury.Count(f => f == "Szkic").ShouldBe(1);
        faktury.Count(f => f == "Wystawiona").ShouldBeGreaterThanOrEqualTo(1);
        (await api.GetJsonAsync("/api/v1/zakupy", demo)).GetProperty("items").GetArrayLength().ShouldBeGreaterThan(0);
        (await api.GetJsonAsync("/api/v1/platnosci", demo)).GetProperty("items").GetArrayLength().ShouldBeGreaterThan(0);
        (await api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026", demo)).GetProperty("items").GetArrayLength().ShouldBeGreaterThan(0);
        (await api.GetJsonAsync("/api/v1/pojazdy", demo)).GetArrayLength().ShouldBe(1);

        // Idempotencja: drugie uruchomienie nic nie zmienia i nie zwraca hasła.
        var again = await seeder.RunAsync(factory.CreateClient, ct);
        again.Status.ShouldBe(DemoSeedStatus.AlreadySeeded);
        again.OwnerPassword.ShouldBeNull();
        (await api.GetJsonAsync("/api/v1/kontrahenci", demo)).GetProperty("items").GetArrayLength().ShouldBe(kontrahenci.GetArrayLength());

        // Izolacja: inny użytkownik z własną firmą nie widzi danych demo, a demo nie widzi cudzych.
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Prawdziwa firma");
        (await api.GetJsonAsync("/api/v1/kontrahenci", otherToken)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync("/api/v1/zalaczniki", otherToken)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kontrahenci/{pierwszy}", otherToken)).ShouldBe(HttpStatusCode.NotFound);
        using var created = await api.PostAsync("/api/v1/kontrahenci", new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Cudzy", kraj = "PL", dostawca = true, odbiorca = false }, otherToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await api.GetJsonAsync("/api/v1/kontrahenci", demo)).GetProperty("items").GetArrayLength().ShouldBe(kontrahenci.GetArrayLength());

        // Po pojawieniu się danych spoza demo ponowne wgranie nadal jest bezpieczne (znacznik), a nowa baza byłaby odrzucona (test niżej).
        (await seeder.RunAsync(factory.CreateClient, ct)).Status.ShouldBe(DemoSeedStatus.AlreadySeeded);
    }
}

/// <summary>Odmowa przy danych rzeczywistych: nic nie jest tworzone.</summary>
public sealed class DemoRefusalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Demo_odmawia_gdy_w_bazie_sa_konta_rzeczywiste()
    {
        var api = new AuthApi(factory);
        await api.RegisterAndLoginAsync();
        using var scope = factory.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DemoSeeder>();

        var result = await seeder.RunAsync(factory.CreateClient, TestContext.Current.CancellationToken);

        result.Status.ShouldBe(DemoSeedStatus.Refused);
        result.OwnerPassword.ShouldBeNull();
        var inspection = await scope.ServiceProvider.GetRequiredService<IDemoStateStore>()
            .InspectAsync(scope.ServiceProvider.GetRequiredService<IOptions<DemoOptions>>().Value.OwnerEmail, TestContext.Current.CancellationToken);
        inspection.DemoUserExists.ShouldBeFalse();
    }
}

/// <summary>Zasady środowiska i rozszerzalność (bez bazy: porty zastąpione atrapami).</summary>
public sealed class DemoPolicyTests(ApiFactory factory) : IClassFixture<ApiFactory>, IDisposable
{
    private readonly List<IServiceScope> _scopes = [];

    public void Dispose() => _scopes.ForEach(s => s.Dispose());

    private DemoSeeder Seeder(bool production, bool allowInProduction, DemoInspection inspection, params IDemoDataContributor[] contributors)
    {
        var scope = factory.Services.CreateScope();
        _scopes.Add(scope);
        return new DemoSeeder(
            Options.Create(new DemoOptions { AllowInProduction = allowInProduction }),
            new FakeDemoEnvironment(production),
            new FakeDemoState(inspection),
            scope.ServiceProvider.GetRequiredService<IIdentityGateway>(),
            scope.ServiceProvider.GetRequiredService<IDemoApiFactory>(),
            contributors);
    }

    [Fact]
    public async Task Produkcja_bez_jawnej_zgody_jest_odrzucana_przed_jakimkolwiek_dostepem_do_danych()
    {
        var result = await Seeder(true, false, new DemoInspection(0, false, false)).RunAsync(factory.CreateClient, TestContext.Current.CancellationToken);
        result.Status.ShouldBe(DemoSeedStatus.Refused);
        result.Message.ShouldContain("Production");
    }

    [Fact]
    public async Task Produkcja_z_jawna_zgoda_nadal_odmawia_przy_danych_rzeczywistych()
    {
        var result = await Seeder(true, true, new DemoInspection(3, false, false)).RunAsync(factory.CreateClient, TestContext.Current.CancellationToken);
        result.Status.ShouldBe(DemoSeedStatus.Refused);
        result.Message.ShouldContain("spoza demo");
    }

    [Fact]
    public async Task Nowy_dostawca_danych_demo_jest_wolany_z_kontekstem_firmy_demo()
    {
        var recorder = new RecordingContributor();
        var result = await Seeder(false, false, new DemoInspection(0, false, false), recorder).RunAsync(factory.CreateClient, TestContext.Current.CancellationToken);
        result.Status.ShouldBe(DemoSeedStatus.Created, result.Message);
        recorder.TenantId.ShouldBe(result.TenantId);
        recorder.KontrahenciWidziani.ShouldBe(0);
    }

    private sealed class RecordingContributor : IDemoDataContributor
    {
        public string Name => "Test";

        public int Order => 1;

        public Guid? TenantId { get; private set; }

        public int KontrahenciWidziani { get; private set; } = -1;

        public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
        {
            TenantId = context.TenantId;
            KontrahenciWidziani = await context.Api.CountAsync("/api/v1/kontrahenci", "items", cancellationToken);
        }
    }
}
