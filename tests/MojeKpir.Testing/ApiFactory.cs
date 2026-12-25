using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Infrastructure.Akcje;
using MojeKpir.Infrastructure.Messaging.Outbox;
using MojeKpir.Infrastructure.Reguly;
using MojeKpir.Testing.Postgres;
using Xunit;

namespace MojeKpir.Testing;

/// <summary>
/// Fabryka hosta API dla testów integracyjnych: środowisko <see cref="EnvironmentName"/> (zachowanie jak poza
/// Development), kontrolowany czas (<see cref="FakeTimeProvider"/>), baza PostgreSQL (fixture, migrowana) i
/// endpoint testowy rzucający wyjątek.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string EnvironmentName = "Testing";

    /// <summary>Endpoint istniejący wyłącznie w fabryce testowej; zawsze rzuca wyjątek.</summary>
    public const string ThrowingEndpointPath = "/__test/throw";

    /// <summary>Komunikat wyjątku, który nie może wyciec do odpowiedzi HTTP.</summary>
    public const string SecretExceptionMessage = "sekretny-szczegol-wyjatku";

    private readonly PostgresFixture _postgres = new();

    /// <summary>Środowisko hosta; fabryki pochodne mogą je zmienić (np. Development dla dokumentacji API).</summary>
    protected virtual string HostEnvironment => EnvironmentName;

    /// <summary>Wiadomości e-mail „wysłane” przez aplikację (zamiast SMTP).</summary>
    public CollectingEmailSender Emails { get; } = new();

    /// <summary>Zdarzenia logów Serilog (do testów: dane wrażliwe nie mogą trafić do logów).</summary>
    public CollectingLogSink LogSink { get; } = new();

    /// <summary>Klucz KEK w katalogu tymczasowym fabryki.</summary>
    private readonly string _keyDirectory = Path.Combine(Path.GetTempPath(), "mojekpir-test-keys-" + Guid.CreateVersion7().ToString("N"));

    /// <summary>Przetwarza outbox do opróżnienia (hosted services są w testach wyłączone).</summary>
    public async Task DrainOutboxAsync()
    {
        var runner = Services.GetRequiredService<OutboxRunner>();
        while (await runner.RunOnceAsync(CancellationToken.None) > 0)
        {
        }
    }

    /// <summary>Webhooki akcji własnych „wysłane” przez aplikację (zamiast połączeń HTTP); host <see cref="WebhookTestHost"/> jest na allowliście.</summary>
    public CollectingWebhookTransport Webhooks { get; } = new();

    /// <summary>Źródło kursów NBP podmienione w testach (brak ruchu sieciowego).</summary>
    public FakeExchangeRateSource KursyNbp { get; } = new();

    /// <summary>Wykaz podatników VAT i VIES podmienione w testach (brak ruchu sieciowego); połączenie jest wyłączone, dopóki test go nie włączy.</summary>
    public FakeRejestry Rejestry { get; } = new();

    public const string WebhookTestHost = "hooks.example.com";

    /// <summary>Limit rozmiaru załącznika w testach (256 KiB — kilka porcji szyfrowania, a test przekroczenia jest szybki).</summary>
    public const long MaksRozmiarZalacznika = 256 * 1024;

    /// <summary>Katalog lokalnego magazynu załączników fabryki (usuwany razem z fabryką).</summary>
    public string ZalacznikiDirectory => Path.Combine(_keyDirectory, "zalaczniki");

    public FakeTimeProvider TimeProvider { get; } = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    /// <summary>Connection string roli aplikacyjnej do bazy testowej fixture (np. dla testów wysyłających SQL wprost).</summary>
    public string AppConnectionString => _postgres.AppConnectionString;

    /// <summary>Connection string właściciela bazy (omija ograniczenia roli aplikacyjnej) — do symulacji manipulacji na poziomie bazy.</summary>
    public string OwnerConnectionString => _postgres.OwnerConnectionString;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await RuleDataSeeder.SeedAsync(_postgres.OwnerConnectionString, [typeof(RuleDataSeeder).Assembly], CancellationToken.None);
    }

    public new async ValueTask DisposeAsync()
    {
        try
        {
            await KontrolaSzyfrogramow.SprawdzAsync(Services, _postgres.AdminConnectionString, CancellationToken.None);
        }
        finally
        {
            await _postgres.DisposeAsync();
            await base.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(HostEnvironment);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:App"] = _postgres.AppConnectionString,
            ["Pagination:CursorKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Identity:PasswordHashIterations"] = "1000",
            ["Security:RequireMfaForPrivilegedRoles"] = "false",
            ["Reguly:WymagajWeryfikacji"] = "false",
            ["Keys:Local:Path"] = Path.Combine(_keyDirectory, "kek.bin"),
            ["Identity:SessionStatusCacheSeconds"] = "0",
            ["RateLimiting:AuthPermitPerMinute"] = "100000",
            ["RateLimiting:IdentityPermitPerMinute"] = "100000",
            ["RateLimiting:DefaultPermitPerMinute"] = "100000",
            ["Akcje:Webhook:DozwoloneHosty:0"] = WebhookTestHost,
            ["Zalaczniki:Katalog"] = Path.Combine(_keyDirectory, "zalaczniki"),
            ["Backup:Katalog"] = Path.Combine(_keyDirectory, "backup"),
            ["Zalaczniki:MaksRozmiarBajtow"] = MaksRozmiarZalacznika.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(TimeProvider);
            services.AddSingleton(Emails);
            services.AddSingleton<Serilog.Core.ILogEventSink>(LogSink);
            services.AddSingleton(LogSink);
            services.AddSingleton<IEmailSender>(Emails);
            services.AddSingleton<IWebhookTransport>(Webhooks);
            services.AddSingleton<MojeKpir.Application.KursyWalut.IExchangeRateSource>(KursyNbp);
            services.AddSingleton<MojeKpir.Application.Kontrahenci.Weryfikacje.IBialaListaVatClient>(Rejestry);
            services.AddSingleton<MojeKpir.Application.Kontrahenci.Weryfikacje.IViesClient>(Rejestry);
            services.AddSingleton<IStartupFilter, ThrowingEndpointStartupFilter>();

            // Testy API wołają przetwarzanie outboxa/jobów deterministycznie (driver), a nie przez pętle w tle.
            services.RemoveAll<IHostedService>();
        });
    }
}
