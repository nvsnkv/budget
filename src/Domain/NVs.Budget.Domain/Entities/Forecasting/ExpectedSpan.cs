using NMoneys;

namespace NVs.Budget.Domain.Entities.Forecasting;

public class ExpectedSpan
{
    public ExpectedSpan(DateTime from, DateTime till, Money amount, decimal tolerance = 0)
    {
        if (till <= from)
        {
            throw new ArgumentException("Span end must be later than its start!", nameof(till));
        }

        if (tolerance < 0)
        {
            throw new ArgumentException("Tolerance cannot be negative!", nameof(tolerance));
        }

        From = from;
        Till = till;
        Amount = amount;
        Tolerance = tolerance;
    }

    public DateTime From { get; }

    public DateTime Till { get; }

    public Money Amount { get; }

    public decimal Tolerance { get; }

    public bool Overlaps(ExpectedSpan other) => Overlaps(other.From, other.Till);

    public bool Overlaps(DateTime from, DateTime till) => From < till && Till > from;
}
