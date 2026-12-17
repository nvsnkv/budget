using FluentResults;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Infrastructure.Persistence.Contracts.Accounting;

namespace NVs.Budget.Application.Tests.Fakes;

internal sealed class FakeBudgetsRepository : FakeRepository<TrackedBudget>, IBudgetsRepository
{
    public Task<Result<TrackedBudget>> Register(UnregisteredBudget newBudget, Owner owner, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var result = new TrackedBudget(id, newBudget.Name, new[] { owner }, [], [], [LogbookCriteria.Universal])
        {
            Version = Guid.NewGuid().ToString()
        };

        Data.Add(result);
        return Task.FromResult(Result.Ok(result));
    }

    /// <summary>
    /// Mirrors the EF repository: locates the target by id and enforces optimistic concurrency
    /// (a stale or missing version fails instead of silently overwriting).
    /// </summary>
    Task<Result<TrackedBudget>> IBudgetsRepository.Update(TrackedBudget budget, CancellationToken ct)
    {
        var target = Data.FirstOrDefault(b => b.Id == budget.Id);
        if (target is null)
        {
            return Task.FromResult(Result.Fail<TrackedBudget>($"Budget with id {budget.Id} does not exist"));
        }

        if (budget.Version != target.Version)
        {
            return Task.FromResult(Result.Fail<TrackedBudget>(
                $"Version mismatch for budget {budget.Id}: expected {target.Version ?? "<null>"}, got {budget.Version ?? "<null>"}"));
        }

        Data.Remove(target);
        Data.Add(budget);
        return Task.FromResult(Result.Ok(budget));
    }
}
