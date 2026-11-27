using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.UnitTests.SharedKernel;

public sealed class ResultTests
{
    private static readonly Error Boom = Error.BusinessRule("x.boom", "Boom");

    [Fact]
    public void Value_of_failure_throws()
    {
        Result<int> result = Boom;

        Should.Throw<InvalidOperationException>(() => result.Value);
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(Boom);
    }

    [Fact]
    public void Implicit_conversion_from_value_gives_success()
    {
        Result<int> result = 5;

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(5);
        result.Error.ShouldBe(Error.None);
    }

    [Fact]
    public void Default_result_is_success()
    {
        default(Result).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Failure_with_none_is_rejected()
    {
        Should.Throw<ArgumentException>(() => Result.Failure(Error.None));
        Should.Throw<ArgumentException>(() => Result<int>.Failure(Error.None));
    }

    [Fact]
    public void Bind_short_circuits_on_failure()
    {
        var called = false;
        Result<int> start = Boom;

        var result = start.Bind(v =>
        {
            called = true;
            return Result<int>.Success(v + 1);
        });

        called.ShouldBeFalse();
        result.Error.ShouldBe(Boom);
    }

    [Fact]
    public void Map_Ensure_Tap_Match_work_on_success()
    {
        var tapped = 0;
        Result<int> start = 2;

        var result = start.Map(v => v * 10).Tap(v => tapped = v).Ensure(v => v > 100, Boom);

        tapped.ShouldBe(20);
        result.Error.ShouldBe(Boom);
        start.Match(v => v, _ => -1).ShouldBe(2);
        ((Result<int>)Boom).Match(v => v, e => e.Code.Length).ShouldBe(6);
    }

    [Fact]
    public async Task Async_chain_propagates()
    {
        var ok = await Task.FromResult(Result<int>.Success(1))
            .MapAsync(v => v + 1)
            .BindAsync(v => Task.FromResult(Result<string>.Success(v.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        ok.Value.ShouldBe("2");

        var bad = await Task.FromResult(Result<int>.Failure(Boom)).BindAsync(v => Task.FromResult(Result<int>.Success(v)));
        bad.Error.ShouldBe(Boom);
    }

    [Fact]
    public void Combine_returns_first_failure()
    {
        Result.Combine(Result.Success(), Result.Failure(Boom), Result.Failure(Error.Failure("a", "b"))).Error.ShouldBe(Boom);
        Result.Combine(Result.Success()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Error_factories_set_type()
    {
        Error.Validation("a", "b").Type.ShouldBe(ErrorType.Validation);
        Error.NotFound("a", "b").Type.ShouldBe(ErrorType.NotFound);
        Error.Conflict("a", "b").Type.ShouldBe(ErrorType.Conflict);
        Error.Forbidden("a", "b").Type.ShouldBe(ErrorType.Forbidden);
        Error.Unauthorized("a", "b").Type.ShouldBe(ErrorType.Unauthorized);
        Error.Failure("a", "b").Type.ShouldBe(ErrorType.Failure);
    }
}
