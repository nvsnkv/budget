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
) : OperationQuery(Conditions, OutputCurrency, ExcludeTransfers);
