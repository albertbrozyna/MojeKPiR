using System.Data.Common;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.UnitTests.Messaging;
using MojeKpir.Domain.SharedKernel.Results;
using NSubstitute;

namespace MojeKpir.Application.UnitTests.Security;

public sealed class ZdarzeniaBezpieczenstwaBehaviorTests
{
    private sealed class BladBazy(string stan) : DbException("odrzucone")
    {
        public override string SqlState => stan;
    }

    private readonly IZdarzeniaBezpieczenstwa _zdarzenia = Substitute.For<IZdarzeniaBezpieczenstwa>();

    private Task<Result> WykonajAsync(RequestHandlerDelegate<Result> dalej) =>
        new ZdarzeniaBezpieczenstwaBehavior<UnitOfWorkBehaviorTests.PlainCommand, Result>(_zdarzenia, Substitute.For<ICurrentUser>())
            .Handle(new UnitOfWorkBehaviorTests.PlainCommand(), dalej, CancellationToken.None);

    [Theory]
    [InlineData("42501", 1)]
    [InlineData("23505", 0)]
    public async Task Odrzucenie_zapisu_przez_baze_to_naruszenie_izolacji_a_wyjatek_idzie_dalej(string stan, int ile)
    {
        await Should.ThrowAsync<InvalidOperationException>(() => WykonajAsync(() => throw new InvalidOperationException("x", new BladBazy(stan))));

        _zdarzenia.Received(ile).Zglos(ZdarzenieBezpieczenstwa.NaruszenieIzolacji, "42501", nameof(UnitOfWorkBehaviorTests.PlainCommand), Arg.Any<Guid?>());
    }

    [Theory]
    [InlineData("auth.step_up_wymagany", null)]
    [InlineData("mfa_wymagane", null)]
    [InlineData("tenant.brak_dostepu", ZdarzenieBezpieczenstwa.ObcaFirma)]
    [InlineData("plugin.nowy_kod", ZdarzenieBezpieczenstwa.OdmowaUprawnien)]
    public async Task Odmowa_daje_zdarzenie_a_zwykly_krok_logowania_nie(string kod, string? oczekiwane)
    {
        (await WykonajAsync(() => Task.FromResult<Result>(Error.Forbidden(kod, "x")))).IsFailure.ShouldBeTrue();

        _zdarzenia.ReceivedCalls().Select(c => (string)c.GetArguments()[0]!).ShouldBe(oczekiwane is null ? [] : [oczekiwane]);
    }
}
