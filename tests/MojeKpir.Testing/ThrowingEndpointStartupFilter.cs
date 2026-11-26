using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace MojeKpir.Testing;

/// <summary>
/// Dokłada na końcu potoku endpoint rzucający wyjątek, tak aby przeszedł przez obsługę błędów aplikacji
/// (<c>UseExceptionHandler</c>) — bez rejestrowania go w kodzie produkcyjnym.
/// </summary>
internal sealed class ThrowingEndpointStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app);
        app.Map(ApiFactory.ThrowingEndpointPath, branch => branch.Run(
            (HttpContext _) => throw new InvalidOperationException(ApiFactory.SecretExceptionMessage)));
    };
}
