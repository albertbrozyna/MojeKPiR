using System.Security.Cryptography;
using MojeKpir.Api.Hosting;

namespace MojeKpir.Api.Bff;

/// <summary>
/// Hosting SPA z tego samego origin (ADR-042): pliki z <c>wwwroot</c> + fallback <c>index.html</c> dla ścieżek innych niż API/BFF/health.
/// <c>index.html</c> dostaje CSP z nonce per odpowiedź (placeholder <c>{{CSP_NONCE}}</c> w pliku) i <c>Cache-Control: no-store</c>;
/// zasoby z hashem w nazwie — cache długi i niezmienny. Gdy brak <c>index.html</c> (frontend jeszcze nie zbudowany), fallback nie jest rejestrowany.
/// </summary>
internal static class SpaHosting
{
    public const string NoncePlaceholder = "{{CSP_NONCE}}";

    // Angular zapisuje placeholder z odstępami (`{{ CSP_NONCE }}`); bez tolerancji nonce nie był podstawiany i CSP blokował style.
    private static readonly System.Text.RegularExpressions.Regex NonceRegex =
        new(@"\{\{\s*CSP_NONCE\s*\}\}", System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string ApplyNonce(string html, string nonce) => NonceRegex.Replace(html, nonce);

    private static readonly string[] ReservedPrefixes = ["/api", "/bff", "/health", "/openapi", "/scalar", "/__test"];

    public static string BuildCsp(string nonce) =>
        $"default-src 'self'; script-src 'self' 'nonce-{nonce}'; style-src 'self' 'nonce-{nonce}'; img-src 'self' data:; connect-src 'self'; " +
        "frame-ancestors 'none'; base-uri 'self'; form-action 'self'; require-trusted-types-for 'script'";

    public static WebApplication UseSpaHosting(this WebApplication app)
    {
        var indexPath = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html");
        if (!File.Exists(indexPath))
        {
            return app;
        }

        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context =>
            {
                var name = context.File.Name;
                context.Context.Response.Headers.CacheControl = IsFingerprinted(name) ? "public, max-age=31536000, immutable" : "no-cache";
            },
        });

        app.MapFallback(async (HttpContext http) =>
            {
                if (!HttpMethods.IsGet(http.Request.Method) || ReservedPrefixes.Any(p => http.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
                {
                    return Results.NotFound();
                }

                var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
                var html = ApplyNonce(await File.ReadAllTextAsync(indexPath, http.RequestAborted), nonce);
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers.ContentSecurityPolicy = BuildCsp(nonce);
                return Results.Content(html, "text/html; charset=utf-8");
            })
            .WithSecurityHeadersPolicy(SecurityExtensions.ApiReferencePolicy)
            .AllowAnonymous();
        return app;
    }

    private static bool IsFingerprinted(string fileName) =>
        System.Text.RegularExpressions.Regex.IsMatch(fileName, "[.-][A-Za-z0-9]{8,}\\.(js|css|woff2?|png|svg|webp|ico)$");
}
