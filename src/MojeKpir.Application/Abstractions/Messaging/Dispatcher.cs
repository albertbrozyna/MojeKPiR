using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace MojeKpir.Application.Abstractions.Messaging;

internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<Type, object> Wrappers = new();
    private static readonly ConcurrentDictionary<Type, int> Orders = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var wrapper = (RequestWrapper<TResponse>)Wrappers.GetOrAdd(request.GetType(), CreateWrapper<TResponse>);
        return wrapper.Handle(request, services, cancellationToken);
    }

    private static object CreateWrapper<TResponse>(Type requestType)
    {
        var wrapperType = typeof(RequestWrapperImpl<,>).MakeGenericType(requestType, typeof(TResponse));
        return Activator.CreateInstance(wrapperType)!;
    }

    private static int OrderOf(Type behaviorType) =>
        Orders.GetOrAdd(behaviorType, t => t.GetCustomAttribute<PipelineOrderAttribute>()?.Order ?? 500);

    private abstract class RequestWrapper<TResponse>
    {
        public abstract Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider sp, CancellationToken ct);
    }

    private sealed class RequestWrapperImpl<TRequest, TResponse> : RequestWrapper<TResponse>
        where TRequest : IRequest<TResponse>
    {
        public override Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider sp, CancellationToken ct)
        {
            var handlers = sp.GetServices<IRequestHandler<TRequest, TResponse>>().ToArray();
            if (handlers.Length != 1)
            {
                throw new InvalidOperationException(
                    $"Żądanie {typeof(TRequest).Name} musi mieć dokładnie jeden handler (znaleziono {handlers.Length}).");
            }

            var typed = (TRequest)request;
            RequestHandlerDelegate<TResponse> next = () => handlers[0].Handle(typed, ct);
            var behaviors = sp.GetServices<IPipelineBehavior<TRequest, TResponse>>()
                .OrderByDescending(b => OrderOf(b.GetType()))
                .ToArray();

            foreach (var behavior in behaviors)
            {
                var inner = next;
                next = () => behavior.Handle(typed, inner, ct);
            }

            return next();
        }
    }
}
