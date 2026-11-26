using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace MojeKpir.Testing;

/// <summary>
/// Fabryka hosta API dla testów integracyjnych: środowisko <see cref="EnvironmentName"/> (zachowanie jak poza
/// Development), kontrolowany czas (<see cref="FakeTimeProvider"/>) i endpoint testowy rzucający wyjątek.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string EnvironmentName = "Testing";

    /// <summary>Endpoint istniejący wyłącznie w fabryce testowej; zawsze rzuca wyjątek.</summary>
    public const string ThrowingEndpointPath = "/__test/throw";

    /// <summary>Komunikat wyjątku, który nie może wyciec do odpowiedzi HTTP.</summary>
    public const string SecretExceptionMessage = "sekretny-szczegol-wyjatku";

    /// <summary>Środowisko hosta; fabryki pochodne mogą je zmienić (np. Development dla dokumentacji API).</summary>
    protected virtual string HostEnvironment => EnvironmentName;

    public FakeTimeProvider TimeProvider { get; } = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(HostEnvironment);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(TimeProvider);
            services.AddSingleton<IStartupFilter, ThrowingEndpointStartupFilter>();
        });
    }
}
