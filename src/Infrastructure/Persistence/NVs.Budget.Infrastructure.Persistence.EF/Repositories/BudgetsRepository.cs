using System.Linq.Expressions;
using FluentResults;
using Microsoft.EntityFrameworkCore;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Infrastructure.Persistence.Contracts.Accounting;
using NVs.Budget.Infrastructure.Persistence.EF.Context;
using NVs.Budget.Infrastructure.Persistence.EF.Entities;
using NVs.Budget.Infrastructure.Persistence.EF.Repositories.Results;

namespace NVs.Budget.Infrastructure.Persistence.EF.Repositories;

internal class BudgetsRepository(PersistenceMapper mapper, BudgetContext context, VersionGenerator versionGenerator):
    RepositoryBase<TrackedBudget, Guid, StoredBudget>(mapper, versionGenerator), IBudgetsRepository
{
    private readonly DbSet<StoredOwner> _owners = context.Owners;

    protected override TrackedBudget ToItem(StoredBudget record) => Mapper.ToTrackedBudget(record);

    public async Task<Result<TrackedBudget>> Register(UnregisteredBudget newBudget, Owner owner, CancellationToken ct)
    {
        var storedOwner = await _owners.FirstOrDefaultAsync(o => o.Id == owner.Id, ct);
        if (storedOwner is null)
        {
            return Result.Fail(new OwnerIsNotRegisteredError());
        }

        var budget = new StoredBudget(Guid.Empty, newBudget.Name)
        {
            Owners = { storedOwner }
        };

        BumpVersion(budget);

        var entry = await context.Budgets.AddAsync(budget, ct);
        await context.SaveChangesAsync(ct);

        return Mapper.ToTrackedBudget(entry.Entity);
    }

    protected override IQueryable<StoredBudget> GetData(Expression<Func<StoredBudget, bool>> expression)
    {
        return context.Budgets
            .Include(a => a.Owners.Where(o => !o.Deleted))
            .Include(b => b.TaggingCriteria)
            .Include(b => b.TransferCriteria)
            .Where(expression);
    }

    protected override Task<StoredBudget?> GetTarget(TrackedBudget item, CancellationToken ct)
    {
        return context.Budgets
            .Include(b => b.Owners.Where(o => !o.Deleted))
            .Include(b => b.TaggingCriteria)
            .Include(b => b.TransferCriteria)
            .Where(b => b.Id == item.Id)
            .FirstOrDefaultAsync(ct);
    }

    protected override async Task<Result<StoredBudget>> Update(StoredBudget target, TrackedBudget updated, CancellationToken ct)
    {
        var ids = updated.Owners.Select(o => o.Id).ToArray();
        var newOwners = await context.Owners.Where(o => ids.Contains(o.Id) && !o.Deleted).ToListAsync(ct);
        var missedOwners = updated.Owners.Where(o => newOwners.All(so => so.Id != o.Id)).ToList();
        if (missedOwners.Count != 0)
        {
            var reasons = missedOwners.Select(o => new EntityDoesNotExistError<Owner>(o));
            return Result.Fail(reasons);
        }

        target.Name = updated.Name;
        foreach (var toRemove in target.Owners.Except(newOwners))
        {
            target.Owners.Remove(toRemove);
        }

        foreach (var toAdd in newOwners.Except(target.Owners))
        {
            target.Owners.Add(toAdd);
        }

        target.TaggingCriteria.Clear();
        foreach (var criterion in updated.TaggingCriteria.Select(Mapper.ToStored))
        {
            criterion.Budget = target;
            target.TaggingCriteria.Add(criterion);
        }

        target.TransferCriteria.Clear();
        foreach (var criterion in updated.TransferCriteria.Select(Mapper.ToStored))
        {
            criterion.Budget = target;
            target.TransferCriteria.Add(criterion);
        }

        target.LogbookCriteria.Clear();
        foreach (var criterion in updated.LogbookCriteria.Select(Mapper.ToStored))
        {
            target.LogbookCriteria.Add(criterion);
        }

        target.Expectations.Clear();
        foreach (var expectation in updated.Expectations.Select(Mapper.ToStored))
        {
            target.Expectations.Add(expectation);
        }

        await context.SaveChangesAsync(ct);
        return Result.Ok(target);
    }

    protected override Task Remove(StoredBudget target, CancellationToken ct)
    {
        target.Deleted = true;
        return context.SaveChangesAsync(ct);
    }
}
