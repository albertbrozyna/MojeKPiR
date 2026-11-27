using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Messaging.Behaviors;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Domain.SharedKernel.Results;
using NSubstitute;

namespace MojeKpir.Application.UnitTests.Messaging;

public sealed class UnitOfWorkBehaviorTests
{
    internal sealed record PlainCommand : ICommand;

    [CommitOnFailure]
    internal sealed record PersistentCommand : ICommand;

    // Handlery potrzebne wyłącznie dla walidacji rejestracji skanującej assembly testowe.
    internal sealed class PlainHandler : IRequestHandler<PlainCommand, Result>
    {
        public Task<Result> Handle(PlainCommand request, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
    }

    internal sealed class PersistentHandler : IRequestHandler<PersistentCommand, Result>
    {
        public Task<Result> Handle(PersistentCommand request, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
    }

    private static readonly Result Failed = Error.Unauthorized("x", "x");

    [Fact]
    public async Task Porazka_zwyklej_komendy_robi_rollback()
    {
        var uow = Substitute.For<IUnitOfWork>();
        var behavior = new UnitOfWorkBehavior<PlainCommand, Result>(uow);

        var result = await behavior.Handle(new PlainCommand(), () => Task.FromResult(Failed), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        await uow.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        await uow.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Porazka_komendy_z_CommitOnFailure_zapisuje_zmiany_i_zwraca_blad()
    {
        var uow = Substitute.For<IUnitOfWork>();
        var behavior = new UnitOfWorkBehavior<PersistentCommand, Result>(uow);

        var result = await behavior.Handle(new PersistentCommand(), () => Task.FromResult(Failed), CancellationToken.None);

        result.Error.Code.ShouldBe("x");
        await uow.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await uow.DidNotReceive().RollbackAsync(Arg.Any<CancellationToken>());
    }
}
