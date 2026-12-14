using FluentAssertions;
using FluentResults.Extensions.FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NMoneys;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Infrastructure.Persistence.EF.Repositories;
using NVs.Budget.Infrastructure.Persistence.EF.Tests.Fixtures;

namespace NVs.Budget.Infrastructure.Persistence.EF.Tests;

[Collection(nameof(DatabaseCollectionFixture))]
public class TransfersRepositoryShould(DbContextManager manager) : IClassFixture<DbContextManager>
{
    [Fact]
    public async Task PersistDatesOnRegisterAndGetByDateRangeAndBudget()
    {
        var context = manager.GetDbBudgetContext();
        var mapper = manager.PersistenceMapper;
        var budget = manager.TestData.Budgets.First();

        var operationsRepo = new OperationsRepository(mapper, context, new VersionGenerator(), new BudgetsFinder(context));
        var transfersRepo = new TransfersRepository(mapper, context);

        var recentSource = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc), -100);
        var recentSink = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc), 100);
        var oldSource = await RegisterOperation(operationsRepo, budget, new DateTime(2020, 1, 1, 8, 0, 0, DateTimeKind.Utc), -50);
        var oldSink = await RegisterOperation(operationsRepo, budget, new DateTime(2020, 1, 2, 9, 0, 0, DateTimeKind.Utc), 50);

        var registrationResults = await transfersRepo.Register(
        [
            new TrackedTransfer(recentSource, recentSink, "recent transfer"),
            new TrackedTransfer(oldSource, oldSink, "old transfer")
        ], CancellationToken.None);

        registrationResults.Should().OnlyContain(r => r.IsSuccess);

        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var till = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc);
        var found = await transfersRepo.Get(
            t => t.StartedAt >= from && t.CompletedAt <= till
                 && t.Source.Budget.Id == budget.Id && t.Sink.Budget.Id == budget.Id,
            CancellationToken.None).ToListAsync();

        found.Should().ContainSingle();
        var transfer = found.Single();
        transfer.Comment.Should().Be("recent transfer");
        transfer.StartedAt.Should().Be(recentSource.Timestamp);
        transfer.CompletedAt.Should().Be(recentSink.Timestamp);
        transfer.Accuracy.Should().Be(DetectionAccuracy.Exact);
    }

    [Fact]
    public async Task SyncTransferDatesWhenOperationTimestampChanges()
    {
        var context = manager.GetDbBudgetContext();
        var mapper = manager.PersistenceMapper;
        var budget = manager.TestData.Budgets.Last();

        var operationsRepo = new OperationsRepository(mapper, context, new VersionGenerator(), new BudgetsFinder(context));
        var transfersRepo = new TransfersRepository(mapper, context);

        var source = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc), -100);
        var sink = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc), 100);

        var registrationResults = await transfersRepo.Register(
        [
            new TrackedTransfer(source, sink, "transfer with edited timestamp")
        ], CancellationToken.None);

        registrationResults.Should().OnlyContain(r => r.IsSuccess);

        var newTimestamp = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
        var updatedSource = new TrackedOperation(source.Id, newTimestamp, source.Amount, source.Description, source.Notes, source.Budget, source.Tags, source.Attributes.ToDictionary(a => a.Key, a => a.Value))
        {
            Version = source.Version
        };

        var updateResult = await operationsRepo.Update(AsyncEnumerable.Repeat(updatedSource, 1), CancellationToken.None).SingleAsync();
        updateResult.Should().BeSuccess();

        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var till = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc);
        var found = await transfersRepo.Get(
            t => t.StartedAt >= from && t.CompletedAt <= till
                 && t.Source.Budget.Id == budget.Id && t.Sink.Budget.Id == budget.Id,
            CancellationToken.None).ToListAsync();

        var transfer = found.Should().ContainSingle().Subject;
        transfer.Comment.Should().Be("transfer with edited timestamp");
        transfer.StartedAt.Should().Be(newTimestamp);
        transfer.CompletedAt.Should().Be(sink.Timestamp);
    }

    [Fact]
    public async Task RemoveTransferWhenSourceOrSinkRemoved()
    {
        var context = manager.GetDbBudgetContext();
        var mapper = manager.PersistenceMapper;
        var budget = manager.TestData.Budgets.Skip(1).First();

        var operationsRepo = new OperationsRepository(mapper, context, new VersionGenerator(), new BudgetsFinder(context));
        var transfersRepo = new TransfersRepository(mapper, context);

        var source = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 11, 5, 8, 0, 0, DateTimeKind.Utc), -100);
        var sink = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 11, 6, 9, 0, 0, DateTimeKind.Utc), 100);
        var registrationResults = await transfersRepo.Register([new TrackedTransfer(source, sink, "doomed by source removal")], CancellationToken.None);
        registrationResults.Should().OnlyContain(r => r.IsSuccess);

        var removalResults = await operationsRepo.Remove(AsyncEnumerable.Repeat(source, 1), CancellationToken.None).ToListAsync();
        removalResults.Should().OnlyContain(r => r.IsSuccess);
        await AssertTransferRemoved(transfersRepo, source, sink);

        source = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc), -200);
        sink = await RegisterOperation(operationsRepo, budget, new DateTime(2026, 11, 11, 9, 0, 0, DateTimeKind.Utc), 200);
        registrationResults = await transfersRepo.Register([new TrackedTransfer(source, sink, "doomed by sink removal")], CancellationToken.None);
        registrationResults.Should().OnlyContain(r => r.IsSuccess);

        removalResults = await operationsRepo.Remove(AsyncEnumerable.Repeat(sink, 1), CancellationToken.None).ToListAsync();
        removalResults.Should().OnlyContain(r => r.IsSuccess);
        await AssertTransferRemoved(transfersRepo, source, sink);
    }

    private async Task AssertTransferRemoved(TransfersRepository transfersRepo, TrackedOperation source, TrackedOperation sink)
    {
        var listed = await transfersRepo.Get(t => t.Source.Id == source.Id && t.Sink.Id == sink.Id, CancellationToken.None).ToListAsync();
        listed.Should().BeEmpty();

        // the repository Get already hides transfers with deleted ends, so verify the row itself is gone
        var probe = manager.GetDbBudgetContext();
        var remaining = await probe.Transfers.CountAsync(t => t.Source.Id == source.Id || t.Sink.Id == source.Id || t.Source.Id == sink.Id || t.Sink.Id == sink.Id);
        remaining.Should().Be(0);
    }

    private static async Task<TrackedOperation> RegisterOperation(OperationsRepository repo, TrackedBudget budget, DateTime timestamp, decimal amount)
    {
        var operation = new UnregisteredOperation(timestamp, new Money(amount, Currency.Test), $"operation for {amount}", null);
        var result = await repo.Register(AsyncEnumerable.Repeat(operation, 1), budget, CancellationToken.None).SingleAsync();
        result.Should().BeSuccess();
        return result.Value;
    }
}
