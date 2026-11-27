using Microsoft.Extensions.Logging;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Abstractions.Messaging.Behaviors;

/// <summary>Loguje nazwę typu, czas i kod błędu — nigdy treść żądania.</summary>
[PipelineOrder(100)]
public sealed partial class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger, TimeProvider time)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var name = typeof(TRequest).Name;
        var start = time.GetTimestamp();
        try
        {
            var response = await next().ConfigureAwait(false);
            var elapsed = time.GetElapsedTime(start).TotalMilliseconds;
            var code = ErrorCodeOf(response);
            if (code is null)
            {
                LogSucceeded(name, elapsed);
            }
            else
            {
                LogFailed(name, code, elapsed);
            }

            return response;
        }
        catch (Exception ex)
        {
            LogThrown(ex, name, time.GetElapsedTime(start).TotalMilliseconds);
            throw;
        }
    }

    private static string? ErrorCodeOf(TResponse response) =>
        response is IOperationResult { IsFailure: true } result ? result.Error.Code : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "Obsłużono {Request} w {ElapsedMs} ms")]
    private partial void LogSucceeded(string request, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Żądanie {Request} zakończone błędem {ErrorCode} w {ElapsedMs} ms")]
    private partial void LogFailed(string request, string errorCode, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Żądanie {Request} zakończone wyjątkiem w {ElapsedMs} ms")]
    private partial void LogThrown(Exception ex, string request, double elapsedMs);
}
