namespace MojeKpir.Domain.SharedKernel.Results;

public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? Details = null)
{
    /// <summary>
    /// Argumenty nazwane do tłumaczenia komunikatu (ADR-064): klucz katalogu = <see cref="Code"/>, a <c>{nazwa}</c> w szablonie to wartość z tego słownika.
    /// Nie jest częścią równości błędu ani kontraktu API (<see cref="Message"/> pozostaje domyślnym tekstem polskim).
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Args { get; init; }

    /// <summary>
    /// Klucz tłumaczenia, gdy różni się od <see cref="Code"/> (ten sam kod API, inny wariant komunikatu, np. <c>rola.systemowa_niezmienialna.usuniecie</c>).
    /// Brak = klucz to <see cref="Code"/>. Nie jest częścią kontraktu API (<c>code</c> w ProblemDetails pozostaje kodem).
    /// </summary>
    public string? Key { get; init; }

    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.None);

    public static Error Validation(string code, string message, IReadOnlyDictionary<string, string[]>? details = null) =>
        new(code, message, ErrorType.Validation, details);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);

    public static Error BusinessRule(string code, string message) => new(code, message, ErrorType.BusinessRule);

    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);

    /// <summary>Kopia błędu z innym kluczem tłumaczenia (wariant komunikatu przy tym samym kodzie).</summary>
    public Error WithKey(string key) => this with { Key = key };

    /// <summary>Kopia błędu z argumentami do tłumaczenia (np. <c>error.WithArgs(("nazwa", "x"))</c>).</summary>
    public Error WithArgs(params (string Name, object? Value)[] args) =>
        this with { Args = args.ToDictionary(a => a.Name, a => a.Value, StringComparer.Ordinal) };
}
