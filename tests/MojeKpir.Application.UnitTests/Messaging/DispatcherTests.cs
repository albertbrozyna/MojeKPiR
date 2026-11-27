using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.UnitTests.Messaging;

public sealed class DispatcherTests
{
    public sealed record Ping(string Text) : ICommand<string>;

    public sealed record Fail : ICommand;

    public sealed record Boom : ICommand;

    public sealed record Query(string Text) : IQuery<string>;

    public sealed record Checked(string Name) : ICommand<string>;

    internal sealed class PingHandler : IRequestHandler<Ping, Result<string>>
    {
        public Task<Result<string>> Handle(Ping request, CancellationToken cancellationToken) =>
            Task.FromResult(Result<string>.Success("pong:" + request.Text));
    }

    internal sealed class FailHandler : IRequestHandler<Fail, Result>
    {
        public Task<Result> Handle(Fail request, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Failure(Error.BusinessRule("t.fail", "x")));
    }

    internal sealed class BoomHandler : IRequestHandler<Boom, Result>
    {
        public Task<Result> Handle(Boom request, CancellationToken cancellationToken) => throw new InvalidOperationException("boom");
    }

    internal sealed class QueryHandler : IRequestHandler<Query, Result<string>>
    {
        public Task<Result<string>> Handle(Query request, CancellationToken cancellationToken) =>
            Task.FromResult(Result<string>.Success(request.Text));
    }

    internal sealed class CheckedHandler : IRequestHandler<Checked, Result<string>>
    {
        public static int Calls { get; set; }

        public Task<Result<string>> Handle(Checked request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result<string>.Success(request.Name));
        }
    }

    internal sealed class CheckedValidator : AbstractValidator<Checked>
    {
        public CheckedValidator() => RuleFor(x => x.Name).NotEmpty().WithMessage("Wymagane.");
    }

    internal sealed class FakeUnitOfWork : IUnitOfWork
    {
        public List<string> Calls { get; } = [];

        public Task BeginAsync(CancellationToken cancellationToken) => Record("begin");

        public Task CommitAsync(CancellationToken cancellationToken) => Record("commit");

        public Task RollbackAsync(CancellationToken cancellationToken) => Record("rollback");

        private Task Record(string call)
        {
            Calls.Add(call);
            return Task.CompletedTask;
        }
    }

    [PipelineOrder(200)]
    internal sealed class ProbeBehavior<TRequest, TResponse>(List<string> trace) : IPipelineBehavior<TRequest, TResponse>
        where TRequest : IRequest<TResponse>
    {
        public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
        {
            trace.Add("probe200");
            return next();
        }
    }

    internal sealed class CapturingLogger : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));

        public void Dispose()
        {
        }
    }

    private static (ServiceProvider Sp, FakeUnitOfWork Uow, List<string> Trace, CapturingLogger Log) Build()
    {
        var config = new ConfigurationBuilder().Build();
        var catalog = ModuleCatalog.Create(config, typeof(DispatcherTests).Assembly);
        var uow = new FakeUnitOfWork();
        var trace = new List<string>();
        var log = new CapturingLogger();
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWork>(uow);
        services.AddSingleton(NSubstitute.Substitute.For<MojeKpir.Application.Tenancy.Abstractions.ITenantContext>());
        services.AddSingleton(NSubstitute.Substitute.For<MojeKpir.Application.Tenancy.Abstractions.ICurrentPermissions>());
        services.AddSingleton(NSubstitute.Substitute.For<MojeKpir.Application.Tenancy.Idempotency.IIdempotencyStore>());
        services.AddSingleton(NSubstitute.Substitute.For<MojeKpir.Application.Security.IAuditLog>());
        var collector = NSubstitute.Substitute.For<MojeKpir.Application.Security.IAuditChangeCollector>();
        NSubstitute.SubstituteExtensions.Returns(
            collector.Collect(),
            new MojeKpir.Application.Security.AuditChanges(
                new Dictionary<string, IReadOnlyDictionary<string, string?>>(), new Dictionary<string, IReadOnlyDictionary<string, string?>>()));
        services.AddSingleton(collector);
        services.AddSingleton(NSubstitute.Substitute.For<MojeKpir.Application.Reguly.IQueryCache>());
        services.AddSingleton(NSubstitute.Substitute.For<MojeKpir.Application.Identity.Abstractions.ICurrentUser>());
        services.AddSingleton(trace);
        services.AddSingleton<ILoggerProvider>(log);
        services.AddLogging();
        services.AddApplication(config, catalog);
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ProbeBehavior<,>));
        return (services.BuildServiceProvider(), uow, trace, log);
    }

    [Fact]
    public async Task Dispatches_to_single_handler()
    {
        var (sp, _, _, _) = Build();
        var result = await sp.CreateScope().ServiceProvider.GetRequiredService<IDispatcher>().Send(new Ping("a"), TestContext.Current.CancellationToken);
        result.Value.ShouldBe("pong:a");
    }

    [Fact]
    public async Task Behaviors_run_in_pipeline_order_and_uow_only_for_commands()
    {
        var (sp, uow, trace, log) = Build();
        var d = sp.CreateScope().ServiceProvider.GetRequiredService<IDispatcher>();

        await d.Send(new Ping("a"), TestContext.Current.CancellationToken);
        trace.ShouldBe(["probe200"]);
        uow.Calls.ShouldBe(["begin", "commit"]);

        uow.Calls.Clear();
        await d.Send(new Query("q"), TestContext.Current.CancellationToken);
        uow.Calls.ShouldBeEmpty();
        log.Messages.ShouldContain(m => m.Contains("Ping", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failure_rolls_back_and_exception_rolls_back()
    {
        var (sp, uow, _, log) = Build();
        var d = sp.CreateScope().ServiceProvider.GetRequiredService<IDispatcher>();

        (await d.Send(new Fail(), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        uow.Calls.ShouldBe(["begin", "rollback"]);
        log.Messages.ShouldContain(m => m.Contains("t.fail", StringComparison.Ordinal));

        uow.Calls.Clear();
        await Should.ThrowAsync<InvalidOperationException>(() => d.Send(new Boom(), TestContext.Current.CancellationToken));
        uow.Calls.ShouldBe(["begin", "rollback"]);
    }

    [Fact]
    public async Task Validation_short_circuits_with_field_details()
    {
        var (sp, uow, _, _) = Build();
        var d = sp.CreateScope().ServiceProvider.GetRequiredService<IDispatcher>();
        CheckedHandler.Calls = 0;

        var bad = await d.Send(new Checked(""), TestContext.Current.CancellationToken);
        bad.Error.Type.ShouldBe(ErrorType.Validation);
        bad.Error.Details!["Name"].ShouldBe(["Wymagane."]);
        CheckedHandler.Calls.ShouldBe(0);
        uow.Calls.ShouldBeEmpty();

        (await d.Send(new Checked("ok"), TestContext.Current.CancellationToken)).Value.ShouldBe("ok");
        CheckedHandler.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Logging_does_not_include_request_content()
    {
        var (sp, _, _, log) = Build();
        await sp.CreateScope().ServiceProvider.GetRequiredService<IDispatcher>().Send(new Ping("SEKRET-123"), TestContext.Current.CancellationToken);
        log.Messages.ShouldNotContain(m => m.Contains("SEKRET-123", StringComparison.Ordinal));
    }

    [Fact]
    public void Startup_validation_detects_missing_handler()
    {
        var config = new ConfigurationBuilder().Build();
        var catalog = ModuleCatalog.Create(config, typeof(DispatcherTests).Assembly);
        var services = new ServiceCollection();
        // brak rejestracji handlerów
        Should.Throw<InvalidOperationException>(() => DependencyInjection.ValidateHandlerRegistrations(services, catalog));
    }

    [Fact]
    public void Startup_validation_passes_when_all_registered()
    {
        var config = new ConfigurationBuilder().Build();
        var catalog = ModuleCatalog.Create(config, typeof(DispatcherTests).Assembly);
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWork, FakeUnitOfWork>();
        services.AddApplication(config, catalog);

        Should.NotThrow(() => DependencyInjection.ValidateHandlerRegistrations(services, catalog));
    }

    [Fact]
    public async Task Duplicate_handler_fails_on_send()
    {
        var (_, _, _, _) = Build();
        var config = new ConfigurationBuilder().Build();
        var catalog = ModuleCatalog.Create(config, typeof(DispatcherTests).Assembly);
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWork, FakeUnitOfWork>();
        services.AddLogging();
        services.AddApplication(config, catalog);
        services.AddScoped<IRequestHandler<Query, Result<string>>, QueryHandler>();
        using var sp = services.BuildServiceProvider();

        await Should.ThrowAsync<InvalidOperationException>(() => sp.CreateScope().ServiceProvider.GetRequiredService<IDispatcher>().Send(new Query("x"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ModuleCatalog_rejects_unknown_enabled_module()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Modules:Enabled:0"] = "nieistnieje" })
            .Build();

        Should.Throw<InvalidOperationException>(() => ModuleCatalog.Create(config, typeof(DispatcherTests).Assembly));
    }
}
