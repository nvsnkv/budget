using FluentResults;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Entities.Forecasting;

namespace NVs.Budget.Infrastructure.Persistence.Contracts.Accounting;

public interface IForecastSnapshotsRepository
{
    Task<Result<TrackedForecastSnapshot>> Register(ForecastSnapshot snapshot, CancellationToken ct);
    Task<Result<TrackedForecastSnapshot>> Get(Guid id, CancellationToken ct);
    Task<IReadOnlyCollection<TrackedForecastSnapshot>> GetByBudgetId(Guid budgetId, CancellationToken ct);
    Task<Result> Remove(TrackedForecastSnapshot snapshot, CancellationToken ct);
}
