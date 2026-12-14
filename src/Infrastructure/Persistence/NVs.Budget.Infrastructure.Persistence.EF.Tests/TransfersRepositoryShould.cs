using FluentAssertions;
using FluentResults.Extensions.FluentAssertions;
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

    private static async Task<TrackedOperation> RegisterOperation(OperationsRepository repo, TrackedBudget budget, DateTime timestamp, decimal amount)
    {
        var operation = new UnregisteredOperation(timestamp, new Money(amount, Currency.Test), $"operation for {amount}", null);
        var result = await repo.Register(AsyncEnumerable.Repeat(operation, 1), budget, CancellationToken.None).SingleAsync();
        result.Should().BeSuccess();
        return result.Value;
    }
}
