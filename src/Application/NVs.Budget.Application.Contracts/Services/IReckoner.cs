using System.Linq.Expressions;
using FluentResults;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Application.Contracts.Queries;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Forecasting;

namespace NVs.Budget.Application.Contracts.Services;

public interface IReckoner
{
    IAsyncEnumerable<TrackedOperation> GetOperations(OperationQuery query, CancellationToken ct);
    Task<CriteriaBasedLogbook> GetLogbook(LogbookQuery query, CancellationToken ct);
    Task<IReadOnlyCollection<IReadOnlyCollection<TrackedOperation>>> GetDuplicates(Expression<Func<TrackedOperation, bool>> criteria, CancellationToken ct);
    Task<Result<Forecast>> GetForecast(ForecastQuery query, CancellationToken ct);
    Task<IReadOnlyCollection<ForecastSnapshot>> GetSnapshots(Guid budgetId, CancellationToken ct);
    Task<Result<ForecastSnapshot>> GetSnapshot(Guid id, CancellationToken ct);
}
