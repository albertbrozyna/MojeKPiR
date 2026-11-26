using System.Globalization;

namespace MojeKpir.Domain.SharedKernel.Money;

/// <summary>Kwota z walutą; zawsze zaokrąglona do miejsc waluty (od zera).</summary>
public readonly record struct Money
{
    private Money(decimal amount, Waluta currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Waluta Currency { get; }

    public bool IsZero => Amount == 0m;

    public bool IsNegative => Amount < 0m;

    public static Money Create(decimal amount, Waluta currency) =>
        new(Zaokraglanie.Kwota(amount, currency.MiejscaDziesietne), currency);

    public static Money Zero(Waluta currency) => new(0m, currency);

    public static Money operator +(Money a, Money b)
    {
        EnsureSame(a, b);
        return new Money(a.Amount + b.Amount, a.Currency);
    }

    public static Money operator -(Money a, Money b)
    {
        EnsureSame(a, b);
        return new Money(a.Amount - b.Amount, a.Currency);
    }

    public static Money Add(Money a, Money b) => a + b;

    public static Money Subtract(Money a, Money b) => a - b;

    public Money Negate() => new(-Amount, Currency);

    public Money Multiply(decimal factor) => Create(Amount * factor, Currency);

    /// <summary>Dzieli kwotę proporcjonalnie do wag; reszta groszy trafia deterministycznie do pierwszych części. Suma części = całość.</summary>
    public IReadOnlyList<Money> Allocate(IReadOnlyList<decimal> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Count == 0 || weights.Any(w => w < 0m) || weights.Sum() <= 0m)
        {
            throw new ArgumentException("Wagi muszą być nieujemne i mieć dodatnią sumę.", nameof(weights));
        }

        var currency = Currency;
        var unit = 1m;
        for (var i = 0; i < currency.MiejscaDziesietne; i++)
        {
            unit /= 10m;
        }

        var total = weights.Sum();
        var amount = Amount;
        var absolute = Math.Abs(amount);
        var parts = weights.Select(w => Math.Floor(absolute * w / total / unit) * unit).ToArray();
        var remainder = absolute - parts.Sum();
        var sign = amount < 0m ? -1m : 1m;

        for (var j = 0; remainder > 0m; j = (j + 1) % parts.Length)
        {
            if (weights[j] == 0m)
            {
                continue;
            }

            parts[j] += unit;
            remainder -= unit;
        }

        return parts.Select(p => new Money(sign * p, currency)).ToArray();
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Amount.ToString($"F{Currency.MiejscaDziesietne}", CultureInfo.InvariantCulture)} {Currency}");

    private static void EnsureSame(Money a, Money b)
    {
        if (a.Currency != b.Currency)
        {
            throw new InvalidOperationException($"Różne waluty: {a.Currency} i {b.Currency}.");
        }
    }
}
