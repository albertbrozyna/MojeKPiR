using System.Collections.Concurrent;
using System.Reflection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Tenancy.Idempotency;

/// <summary>Komenda obsługująca nagłówek <c>Idempotency-Key</c> (ADR-017): ten sam klucz + ta sama treść = ta sama odpowiedź.</summary>
public interface IIdempotentCommand
{
    string? IdempotencyKey { get; }
}

public enum IdempotencyState
{
    Started = 1,
    InProgress = 2,
    Mismatch = 3,
    Completed = 4,
}

public sealed record IdempotencyBegin(IdempotencyState State, object? Value);

/// <summary>Magazyn rekordów idempotencji; operacje w osobnych krótkich transakcjach (rekord „w toku” przed handlerem, wynik po commit).</summary>
public interface IIdempotencyStore
{
    /// <summary>Sprawdza/rezerwuje klucz; hash treści liczy magazyn z obiektu żądania, wartość odpowiedzi ma typ <paramref name="valueType"/>.</summary>
    Task<IdempotencyBegin> BeginAsync(string key, object request, Type? valueType, CancellationToken cancellationToken);

    Task CompleteAsync(string key, object? value, Type? valueType, CancellationToken cancellationToken);

    Task AbandonAsync(string key, CancellationToken cancellationToken);
}

/// <summary>
/// Idempotencja komend: w toku → 409, ten sam klucz z inną treścią → 422, zakończony → zapisana odpowiedź.
/// Porażka handlera zwalnia klucz (ponowienie wykonuje komendę od nowa).
/// </summary>
[PipelineOrder(500)]
public sealed class IdempotencyBehavior<TRequest, TResponse>(IIdempotencyStore store)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool IsIdempotent = typeof(IIdempotentCommand).IsAssignableFrom(typeof(TRequest));
    private static readonly ConcurrentDictionary<Type, ResponseAccessor> Accessors = new();

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!IsIdempotent || ((IIdempotentCommand)request).IdempotencyKey is not { Length: > 0 } key)
        {
            return await next().ConfigureAwait(false);
        }

        var accessor = Accessors.GetOrAdd(typeof(TResponse), t => new ResponseAccessor(t));
        var begin = await store.BeginAsync(key, request, accessor.ValueType, cancellationToken).ConfigureAwait(false);
        switch (begin.State)
        {
            case IdempotencyState.InProgress:
                return TResponse.Failure(Error.Conflict("idempotency.w_toku", "Żądanie z tym kluczem jest w trakcie przetwarzania."));
            case IdempotencyState.Mismatch:
                return TResponse.Failure(Error.BusinessRule("idempotency.inna_tresc", "Klucz idempotencji został użyty z inną treścią żądania."));
            case IdempotencyState.Completed:
                return accessor.Restore<TResponse>(begin.Value);
        }

        TResponse response;
        try
        {
            response = await next().ConfigureAwait(false);
        }
        catch
        {
            await store.AbandonAsync(key, CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        if (response is IOperationResult { IsFailure: true })
        {
            await store.AbandonAsync(key, CancellationToken.None).ConfigureAwait(false);
            return response;
        }

        await store.CompleteAsync(key, accessor.ValueOf(response!), accessor.ValueType, cancellationToken).ConfigureAwait(false);
        return response;
    }

    /// <summary>Serializacja/odtworzenie wartości <c>Result</c>/<c>Result&lt;T&gt;</c> bez znajomości T w czasie kompilacji.</summary>
    private sealed class ResponseAccessor
    {
        private readonly PropertyInfo? _valueProperty;
        private readonly MethodInfo? _success;

        public ResponseAccessor(Type responseType)
        {
            if (responseType.IsGenericType)
            {
                ValueType = responseType.GetGenericArguments()[0];
                _valueProperty = responseType.GetProperty("Value");
                _success = responseType.GetMethod("Success", [ValueType]);
            }
        }

        public Type? ValueType { get; }

        public object? ValueOf(object response) => _valueProperty?.GetValue(response);

        public T Restore<T>(object? value) =>
            ValueType is null ? (T)(object)Result.Success() : (T)_success!.Invoke(null, [value])!;
    }
}
