using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Tlumaczenia;

/// <summary>
/// ProblemDetails (RFC 9457) z tytułem tłumaczonym w momencie zapisu odpowiedzi, w języku żądania (ADR-064). Kształt i pola
/// (<c>status</c>, <c>code</c>, <c>errors</c>) nie zmieniają się — tylko <c>title</c>. Bez zarejestrowanego tłumacza (hosty testowe) zostaje tekst z kodu.
/// </summary>
public sealed class LocalizedProblem(Error error, int status) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var translator = httpContext.RequestServices.GetService<ITranslator>();
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };

        string title;
        if (error.Type == ErrorType.Failure)
        {
            // Błąd wewnętrzny: bez szczegółów dla klienta.
            title = translator?.T("error.internal") ?? "Wystąpił błąd.";
        }
        else
        {
            title = translator is null ? error.Message : translator.Translate(error);
            if (error.Type == ErrorType.Validation && error.Details is not null)
            {
                extensions["errors"] = error.Details;
            }
        }

        return Results.Problem(statusCode: status, title: title, extensions: extensions).ExecuteAsync(httpContext);
    }
}
