using System.Text;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;

namespace MojeKpir.Api.Hosting;

/// <summary>
/// Tekst, którego PostgreSQL nie przyjmie (znak NUL, samotny surogat), to błąd klienta (400), a nie awaria serwera (500).
/// Dotyczy dowolnego pola tekstowego i parametru zapytania; treść wyjątku nie trafia do odpowiedzi (T22).
/// </summary>
internal sealed class InvalidTextExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    // 22021 character_not_in_repertoire, 22P05 untranslatable_character (np. \u0000 w jsonb).
    private static readonly HashSet<string> SqlStates = new(StringComparer.Ordinal) { "22021", "22P05" };

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (!IsInvalidText(exception))
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails =
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Dane zawierają niedozwolone znaki (NUL lub niepoprawny Unicode).",
                Extensions = { ["code"] = "zadanie.niepoprawny_tekst" },
            },
        });
    }

    internal static bool IsInvalidText(Exception? exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is EncoderFallbackException || (e is PostgresException pg && SqlStates.Contains(pg.SqlState)))
            {
                return true;
            }
        }

        return false;
    }
}
