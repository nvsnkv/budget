using System.Linq.Expressions;
using NMoneys;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.ValueObjects.Criteria;

namespace NVs.Budget.Application.Contracts.Queries;

public record ForecastQuery(
    Criterion LogbookCriterion,
    IReadOnlyCollection<Expectation> Expectations,
    IReadOnlyList<(DateTime From, DateTime Till)> Ranges,
    Currency? OutputCurrency = null,
    Expression<Func<TrackedOperation, bool>>? Conditions = null,
    bool ExcludeTransfers = true
) : OperationQuery(Conditions, OutputCurrency, ExcludeTransfers)
{
    /// <summary>
    /// Builds a query scoped to a single budget and to the time window the forecast needs:
    /// the union of the view ranges and the bounds of the expectation spans (spans crossing a
    /// range boundary must still see the operations outside the ranges to be matched correctly).
    /// </summary>
    public static ForecastQuery ForBudget(
        TrackedBudget budget,
        Criterion logbookCriterion,
        IReadOnlyList<(DateTime From, DateTime Till)> ranges,
        Currency? outputCurrency = null)
    {
        var from = ranges.Min(r => r.From);
        var till = ranges.Max(r => r.Till);

        foreach (var expectation in budget.Expectations)
        {
            if (expectation.IsEmpty)
            {
                continue;
            }

            if (expectation.From < from) { from = expectation.From; }
            if (expectation.Till > till) { till = expectation.Till; }
        }

        var budgetId = budget.Id;
        Expression<Func<TrackedOperation, bool>> conditions = o =>
            o.Budget.Id == budgetId && o.Timestamp >= from && o.Timestamp < till;

        return new ForecastQuery(logbookCriterion, budget.Expectations, ranges, outputCurrency, conditions);
    }
}
