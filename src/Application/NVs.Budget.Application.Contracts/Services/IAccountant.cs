using System.Linq.Expressions;
using FluentResults;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Application.Contracts.Options;
using NVs.Budget.Application.Contracts.Results;
using NVs.Budget.Domain.Entities.Forecasting;

namespace NVs.Budget.Application.Contracts.Services;

public interface IAccountant
{
    Task<ImportResult> ImportOperations(IAsyncEnumerable<UnregisteredOperation> unregistered, TrackedBudget budget, ImportOptions options, CancellationToken ct);
    Task<UpdateResult> Update(IAsyncEnumerable<TrackedOperation> operations, TrackedBudget budget, UpdateOptions options, CancellationToken ct);
    Task<Result> Remove(Expression<Func<TrackedOperation, bool>> criteria, CancellationToken ct);
    Task<TransfersList> GetTransfers(DateTime from, DateTime till, TrackedBudget budget, DetectionAccuracy? accuracy, CancellationToken ct);
    Task<Result> RegisterTransfers(IAsyncEnumerable<UnregisteredTransfer> transfers, CancellationToken ct);
    Task<Result> RemoveTransfers(IAsyncEnumerable<TrackedTransfer> transfers, CancellationToken ct);
    Task<Result> SetExpectations(TrackedBudget budget, IEnumerable<Expectation> expectations, CancellationToken ct);
    Task<Result<ForecastSnapshot>> SaveSnapshot(ForecastSnapshot snapshot, CancellationToken ct);
    Task<Result> RemoveSnapshot(ForecastSnapshot snapshot, CancellationToken ct);
}
