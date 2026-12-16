namespace TicketGate.Domain;

/// <summary>An amount in Brazilian reais (BRL): never negative, never finer than cents.</summary>
public sealed record Money
{
    private Money(decimal amount) => Amount = amount;

    public decimal Amount { get; }

    public static Money Brl(decimal amount)
    {
        if (amount < 0)
        {
            throw new DomainException("An amount of money cannot be negative.");
        }

        if (decimal.Round(amount, 2) != amount)
        {
            throw new DomainException("An amount of money cannot be finer than cents.");
        }

        return new Money(amount);
    }
}
