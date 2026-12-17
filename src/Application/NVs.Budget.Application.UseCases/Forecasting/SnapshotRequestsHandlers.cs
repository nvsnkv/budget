using FluentResults;
using MediatR;
using NVs.Budget.Application.Contracts.Errors.Accounting;
using NVs.Budget.Application.Contracts.Queries;
using NVs.Budget.Application.Contracts.Services;
using NVs.Budget.Application.Contracts.UseCases.Forecasting;
using NVs.Budget.Domain.Entities.Forecasting;

namespace NVs.Budget.Application.UseCases.Forecasting;

internal class ListForecastSnapshotsQueryHandler(IReckoner reckoner) : IRequestHandler<ListForecastSnapshotsQuery, IReadOnlyCollection<ForecastSnapshot>>
{
    public Task<IReadOnlyCollection<ForecastSnapshot>> Handle(ListForecastSnapshotsQuery request, CancellationToken cancellationToken) =>
        reckoner.GetSnapshots(request.BudgetId, cancellationToken);
}

internal class GetForecastSnapshotQueryHandler(IReckoner reckoner) : IRequestHandler<GetForecastSnapshotQuery, Result<ForecastSnapshot>>
{
    public Task<Result<ForecastSnapshot>> Handle(GetForecastSnapshotQuery request, CancellationToken cancellationToken) =>
        reckoner.GetSnapshot(request.SnapshotId, cancellationToken);
}

internal class RemoveForecastSnapshotCommandHandler(IAccountant accountant) : IRequestHandler<RemoveForecastSnapshotCommand, Result>
{
    public Task<Result> Handle(RemoveForecastSnapshotCommand request, CancellationToken cancellationToken) =>
        accountant.RemoveSnapshot(request.Snapshot, cancellationToken);
}

internal class CompareForecastSnapshotQueryHandler(IReckoner reckoner, IBudgetManager manager)
    : IRequestHandler<CompareForecastSnapshotQuery, Result<ForecastComparison>>
{
    public async Task<Result<ForecastComparison>> Handle(CompareForecastSnapshotQuery request, CancellationToken cancellationToken)
    {
        var snapshotResult = await reckoner.GetSnapshot(request.SnapshotId, cancellationToken);
        if (snapshotResult.IsFailed)
        {
            return Result.Fail<ForecastComparison>(snapshotResult.Errors);
        }

        var snapshot = snapshotResult.Value;
        var budget = (await manager.GetOwnedBudgets(cancellationToken)).FirstOrDefault(b => b.Id == snapshot.BudgetId);
        if (budget is null)
        {
            return Result.Fail<ForecastComparison>(new BudgetDoesNotExistError(snapshot.BudgetId));
        }

        var criteria = budget.LogbookCriteria.FirstOrDefault(c => string.Equals(c.Description, snapshot.LogbookCriteriaName, StringComparison.OrdinalIgnoreCase))
                       ?? budget.LogbookCriteria.First();

        var ranges = snapshot.Cells.Select(c => (c.From, c.Till))
            .Distinct()
            .OrderBy(r => r.From)
            .ThenBy(r => r.Till)
            .ToList();
        if (ranges.Count == 0)
        {
            ranges.Add((snapshot.From, snapshot.Till));
        }

        var forecastResult = await reckoner.GetForecast(
            new ForecastQuery(criteria.GetCriterion(), budget.Expectations, ranges, snapshot.OutputCurrency),
            cancellationToken);

        if (forecastResult.IsFailed)
        {
            return Result.Fail<ForecastComparison>(forecastResult.Errors);
        }

        return Result.Ok(snapshot.CompareTo(forecastResult.Value)).WithReasons(forecastResult.Reasons);
    }
}
