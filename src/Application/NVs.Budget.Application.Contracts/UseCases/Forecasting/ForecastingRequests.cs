using FluentResults;
using MediatR;
using NMoneys;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.ValueObjects.Criteria;

namespace NVs.Budget.Application.Contracts.UseCases.Forecasting;

public record GetForecastQuery(
    TrackedBudget Budget,
    Criterion LogbookCriterion,
    IReadOnlyList<(DateTime From, DateTime Till)> Ranges,
    Currency? OutputCurrency
) : IRequest<Result<Forecast>>;

public record SetExpectationsCommand(
    TrackedBudget Budget,
    IReadOnlyCollection<Expectation> Expectations
) : IRequest<Result>;

public record SaveForecastSnapshotCommand(
    TrackedBudget Budget,
    Criterion LogbookCriterion,
    string Name,
    IReadOnlyList<(DateTime From, DateTime Till)> Ranges,
    Currency? OutputCurrency,
    DateTime From,
    DateTime Till
) : IRequest<Result<ForecastSnapshot>>;

public record ListForecastSnapshotsQuery(Guid BudgetId) : IRequest<IReadOnlyCollection<ForecastSnapshot>>;

public record GetForecastSnapshotQuery(Guid SnapshotId) : IRequest<Result<ForecastSnapshot>>;

public record RemoveForecastSnapshotCommand(ForecastSnapshot Snapshot) : IRequest<Result>;

public record CompareForecastSnapshotQuery(Guid SnapshotId) : IRequest<Result<ForecastComparison>>;
