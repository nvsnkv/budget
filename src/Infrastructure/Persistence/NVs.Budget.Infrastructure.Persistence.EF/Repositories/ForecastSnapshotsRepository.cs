using FluentResults;
using Microsoft.EntityFrameworkCore;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Application.Contracts.Errors.Accounting;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Infrastructure.Persistence.Contracts.Accounting;
using NVs.Budget.Infrastructure.Persistence.EF.Context;
using NVs.Budget.Infrastructure.Persistence.EF.Entities;
using NVs.Budget.Infrastructure.Persistence.EF.Repositories.Results;

namespace NVs.Budget.Infrastructure.Persistence.EF.Repositories;

internal class ForecastSnapshotsRepository(PersistenceMapper mapper, BudgetContext context, VersionGenerator generator) : IForecastSnapshotsRepository
{
    public async Task<Result<TrackedForecastSnapshot>> Register(ForecastSnapshot snapshot, CancellationToken ct)
    {
        var budget = await context.Budgets.FirstOrDefaultAsync(b => b.Id == snapshot.BudgetId && !b.Deleted, ct);
        if (budget is null)
        {
            return Result.Fail(new BudgetDoesNotExistError(snapshot.BudgetId));
        }

        var stored = mapper.ToStored(snapshot);
        stored.Budget = budget;
        stored.Version = generator.Next();

        var entry = await context.ForecastSnapshots.AddAsync(stored, ct);
        await context.SaveChangesAsync(ct);

        return Result.Ok(mapper.ToTrackedForecastSnapshot(entry.Entity));
    }

    public async Task<Result<TrackedForecastSnapshot>> Get(Guid id, CancellationToken ct)
    {
        var stored = await context.ForecastSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id && !s.Deleted, ct);

        return stored is null
            ? Result.Fail(new SnapshotDoesNotExistError(id))
            : Result.Ok(mapper.ToTrackedForecastSnapshot(stored));
    }

    public async Task<IReadOnlyCollection<TrackedForecastSnapshot>> GetByBudgetId(Guid budgetId, CancellationToken ct)
    {
        var stored = await context.ForecastSnapshots
            .AsNoTracking()
            .Where(s => s.BudgetId == budgetId && !s.Deleted)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        return stored.Select(mapper.ToTrackedForecastSnapshot).ToList().AsReadOnly();
    }

    public async Task<Result> Remove(TrackedForecastSnapshot snapshot, CancellationToken ct)
    {
        var target = await context.ForecastSnapshots
            .FirstOrDefaultAsync(s => s.Id == snapshot.Id && !s.Deleted, ct);

        if (target is null)
        {
            return Result.Fail(new SnapshotDoesNotExistError(snapshot.Id));
        }

        if (snapshot.Version != target.Version)
        {
            return Result.Fail(new VersionDoesNotMatchError<TrackedForecastSnapshot, Guid>(snapshot));
        }

        context.ForecastSnapshots.Remove(target);
        await context.SaveChangesAsync(ct);

        return Result.Ok();
    }
}
