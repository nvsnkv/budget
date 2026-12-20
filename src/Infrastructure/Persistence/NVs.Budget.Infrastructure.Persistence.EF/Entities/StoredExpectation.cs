namespace NVs.Budget.Infrastructure.Persistence.EF.Entities;

internal class StoredExpectation
{
    public string TargetCriterion { get; set; } = string.Empty;
    public string? Note { get; set; }
    public IList<StoredExpectedSpan> Spans { get; set; } = new List<StoredExpectedSpan>();
}

internal class StoredExpectedSpan
{
    public DateTime From { get; set; }
    public DateTime Till { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal Tolerance { get; set; }
}
