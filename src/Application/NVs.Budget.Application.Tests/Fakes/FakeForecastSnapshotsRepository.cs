using FluentResults;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Infrastructure.Persistence.Contracts.Accounting;

namespace NVs.Budget.Application.Tests.Fakes;

internal sealed class FakeForecastSnapshotsRepository : FakeRepository<TrackedForecastSnapshot>, IForecastSnapshotsRepository
{
    public Task<Result<TrackedForecastSnapshot>> Register(ForecastSnapshot snapshot, CancellationToken ct)
    {
        var tracked = new TrackedForecastSnapshot(
            snapshot.Id,
            snapshot.BudgetId,
            snapshot.Name,
            snapshot.CreatedAt,
            snapshot.LogbookCriteriaName,
            snapshot.OutputCurrency,
            snapshot.From,
            snapshot.Till,
            snapshot.Cells)
        {
            Version = Guid.NewGuid().ToString()
        };

        Data.Add(tracked);
        return Task.FromResult(Result.Ok(tracked));
    }

    public async Task<Result<TrackedForecastSnapshot>> Get(Guid id, CancellationToken ct)
    {
        var found = (await Get(s => s.Id == id, ct)).FirstOrDefault();
        return found is null
            ? Result.Fail(new FakeSnapshotDoesNotExistError(id))
            : Result.Ok(found);
    }

    public async Task<IReadOnlyCollection<TrackedForecastSnapshot>> GetByBudgetId(Guid budgetId, CancellationToken ct)
    {
        return await Get(s => s.BudgetId == budgetId, ct);
    }

    public async Task<Result> Remove(TrackedForecastSnapshot snapshot, CancellationToken ct)
    {
        var target = Data.FirstOrDefault(s => s.Id == snapshot.Id);
        if (target is null)
        {
            return Result.Fail(new FakeSnapshotDoesNotExistError(snapshot.Id));
        }

        if (target.Version != snapshot.Version)
        {
            return Result.Fail(new FakeVersionDoesNotMatchError());
        }

        Data.Remove(target);
        return Result.Ok();
    }

    private class FakeSnapshotDoesNotExistError(Guid id) : IError
    {
        public string Message => "Forecast snapshot with given id does not exist!";
        public Dictionary<string, object> Metadata { get; } = new() { { nameof(id), id } };
        public List<IError> Reasons { get; } = new();
    }

    private class FakeVersionDoesNotMatchError : IError
    {
        public string Message => "Version of entity differs from recorded entity!";
        public Dictionary<string, object> Metadata { get; } = new();
        public List<IError> Reasons { get; } = new();
    }
}
