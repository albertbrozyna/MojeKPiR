using MojeKpir.Domain.SharedKernel.Money;

namespace MojeKpir.Domain.UnitTests.SharedKernel;

public sealed class MoneyTests
{
    private static Money Pln(decimal v) => Money.Create(v, Waluta.PLN);

    [Theory]
    [InlineData("1.005", "1.01")]
    [InlineData("-1.005", "-1.01")]
    [InlineData("2.004", "2.00")]
    [InlineData("0.015", "0.02")]
    [InlineData("-0.015", "-0.02")]
    public void Create_rounds_away_from_zero(string input, string expected) =>
        Pln(decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture)).Amount
            .ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Jpy_has_no_decimals() =>
        Money.Create(10.5m, Waluta.Create("JPY").Value).Amount.ShouldBe(11m);

    [Fact]
    public void Randomized_algebra_holds()
    {
        var rnd = new Random(12345);
        for (var i = 0; i < 500; i++)
        {
            var a = Pln(rnd.Next(-1_000_000, 1_000_000) / 100m);
            var b = Pln(rnd.Next(-1_000_000, 1_000_000) / 100m);
            var c = Pln(rnd.Next(-1_000_000, 1_000_000) / 100m);

            (a + b).ShouldBe(b + a);
            ((a + b) + c).ShouldBe(a + (b + c));
            (a + b - b).ShouldBe(a);
            Pln(a.Amount).ShouldBe(a);
            a.Negate().Negate().ShouldBe(a);
        }
    }

    [Fact]
    public void Different_currencies_throw()
    {
        var eur = Money.Create(1m, Waluta.EUR);
        Should.Throw<InvalidOperationException>(() => Pln(1m) + eur);
        Should.Throw<InvalidOperationException>(() => Pln(1m) - eur);
    }

    [Fact]
    public void Multiply_rounds() => Pln(10m).Multiply(0.123m).Amount.ShouldBe(1.23m);

    [Fact]
    public void Flags_and_tostring()
    {
        Money.Zero(Waluta.PLN).IsZero.ShouldBeTrue();
        Pln(-1m).IsNegative.ShouldBeTrue();
        Pln(1.5m).ToString().ShouldBe("1.50 PLN");
        Money.Add(Pln(1m), Pln(2m)).ShouldBe(Money.Subtract(Pln(4m), Pln(1m)));
    }

    [Fact]
    public void Allocate_sums_to_total_and_is_non_negative_for_positive_weights()
    {
        var rnd = new Random(777);
        for (var i = 0; i < 300; i++)
        {
            var total = Pln(rnd.Next(1, 10_000_000) / 100m);
            var weights = Enumerable.Range(0, rnd.Next(1, 8)).Select(_ => (decimal)rnd.Next(1, 100)).ToArray();

            var parts = total.Allocate(weights);

            parts.Count.ShouldBe(weights.Length);
            parts.Sum(p => p.Amount).ShouldBe(total.Amount);
            parts.ShouldAllBe(p => !p.IsNegative);
        }
    }

    [Fact]
    public void Allocate_handles_negative_total_and_zero_weight()
    {
        var parts = Pln(-0.05m).Allocate([1m, 0m, 1m]);
        parts.Sum(p => p.Amount).ShouldBe(-0.05m);
        parts[1].IsZero.ShouldBeTrue();
        Should.Throw<ArgumentException>(() => Pln(1m).Allocate([]));
        Should.Throw<ArgumentException>(() => Pln(1m).Allocate([0m]));
        Should.Throw<ArgumentException>(() => Pln(1m).Allocate([-1m, 2m]));
    }

    [Theory]
    [InlineData("pln", true)]
    [InlineData("XXX", false)]
    [InlineData("PL", false)]
    [InlineData(null, false)]
    public void Waluta_validation(string? code, bool ok) => Waluta.Create(code).IsSuccess.ShouldBe(ok);

    [Fact]
    public void Default_waluta_is_pln() => default(Waluta).Kod.ShouldBe("PLN");
}
