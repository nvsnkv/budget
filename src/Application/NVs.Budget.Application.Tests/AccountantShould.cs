using AutoFixture;
using FluentAssertions;
using Moq;
using NMoneys;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Application.Contracts.Options;
using NVs.Budget.Application.Services.Accounting;
using NVs.Budget.Application.Services.Accounting.Duplicates;
using NVs.Budget.Application.Tests.Fakes;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Utilities.Expressions;
using NVs.Budget.Utilities.Testing;

namespace NVs.Budget.Application.Tests;

public class AccountantShould
{
    private readonly Fixture _fixture = new();
    private readonly Storage _storage = new();

    private readonly Owner _owner;

    private readonly Accountant _accountant;

    public AccountantShould()
    {
        _fixture.Inject(LogbookCriteria.Universal);
        _fixture.Inject<IEnumerable<LogbookCriteria>>([LogbookCriteria.Universal]);
        _owner = _fixture.Create<Owner>();
        var user = new Mock<IUser>();
        user.Setup(u => u.AsOwner()).Returns(_owner);

        var budgetManager = new BudgetManager(_storage.Budgets, user.Object);

        var duplicatesDetector = new DuplicatesDetector(DuplicatesDetectorOptions.Default);

        _accountant = new(
            _storage.Operations,
            _storage.Transfers,
            budgetManager,
            duplicatesDetector
        );
    }

    [Fact]
    public async Task ImportIncomingTransactions()
    {
        _fixture.SetNamedParameter("owners", Enumerable.Repeat(_owner, 1));
        _fixture.SetNamedParameter("taggingCriteria", Enumerable.Empty<TaggingCriterion>());

        var criterion = ReadableExpressionsParser.Default.ParseBinaryPredicate<TrackedOperation, TrackedOperation>(
            "(l,r) => l.Amount.Amount == r.Amount.Amount * -1 && l.Timestamp.Date == r.Timestamp.Date && l.Description == r.Description"
        );

        _fixture.SetNamedParameter("transferCriteria", (IEnumerable<TransferCriterion>)new[]
        {
            new TransferCriterion(DetectionAccuracy.Exact, "Exact transfer",criterion.Value)
        });
        var budget = _fixture.Create<TrackedBudget>();
        _storage.Budgets.Append([budget]);
        _fixture.ResetNamedParameter<IEnumerable<Owner>>("owners");

        var data = new ImportTestData(_fixture, [budget]);

        var result = await _accountant.ImportOperations(data.Operations, budget, new ImportOptions(DetectionAccuracy.Exact), CancellationToken.None);

        data.VerifyResult(result);
    }

    [Fact]
    public async Task ExcludeRecordedTransfersOutsideOfRequestedDateRange()
    {
        var budget = CreateBudget();
        var oldTransfer = CreateRecordedTransfer(budget, new DateTime(2020, 1, 10, 12, 0, 0, DateTimeKind.Utc), new DateTime(2020, 1, 11, 12, 0, 0, DateTimeKind.Utc), 100);
        var recentTransfer = CreateRecordedTransfer(budget, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), 200);
        _storage.Transfers.Append([oldTransfer, recentTransfer]);

        var result = await _accountant.GetTransfers(
            new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc),
            budget, null, CancellationToken.None);

        result.Recorded.Should().ContainSingle(t => t == recentTransfer);
    }

    [Fact]
    public async Task ExcludeTransfersBelongingToOtherBudgets()
    {
        var criterion = ParseCriterion("(l,r) => l.Amount.Amount == r.Amount.Amount * -1", DetectionAccuracy.Likely);
        var budget = CreateBudget(criterion);
        var anotherBudget = CreateBudget();

        var expectedTransfer = CreateRecordedTransfer(budget, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), 100);
        var foreignTransfer = CreateRecordedTransfer(anotherBudget, new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc), 300);
        _storage.Transfers.Append([expectedTransfer, foreignTransfer]);

        _storage.Operations.Append([
            CreateOperation(budget, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), -400, "withdrawal"),
            CreateOperation(budget, new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), 400, "income"),
            CreateOperation(anotherBudget, new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc), -500, "withdrawal"),
            CreateOperation(anotherBudget, new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc), 500, "income")
        ]);

        var result = await _accountant.GetTransfers(
            new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc),
            budget, null, CancellationToken.None);

        result.Recorded.Should().ContainSingle(t => t == expectedTransfer);

        result.Unregistered.Should().ContainSingle();
        result.Unregistered.Single().Source.Amount.Amount.Should().Be(-400);
    }

    [Fact]
    public async Task FilterUnregisteredTransfersByDetectionAccuracy()
    {
        var exactCriterion = ParseCriterion("(l,r) => l.Amount.Amount == r.Amount.Amount * -1 && l.Description == \"exact\"", DetectionAccuracy.Exact);
        var likelyCriterion = ParseCriterion("(l,r) => l.Amount.Amount == r.Amount.Amount * -1 && l.Description == \"likely\"", DetectionAccuracy.Likely);
        var budget = CreateBudget(exactCriterion, likelyCriterion);

        var recordedTransfer = CreateRecordedTransfer(budget, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), 100);
        _storage.Transfers.Append([recordedTransfer]);

        _storage.Operations.Append([
            CreateOperation(budget, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), -100, "exact"),
            CreateOperation(budget, new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), 100, "exact"),
            CreateOperation(budget, new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc), -50, "likely"),
            CreateOperation(budget, new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc), 50, "likely")
        ]);

        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var till = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc);

        var unfiltered = await _accountant.GetTransfers(from, till, budget, null, CancellationToken.None);
        unfiltered.Unregistered.Should().HaveCount(2);
        unfiltered.Unregistered.Select(t => t.Accuracy).Should().BeEquivalentTo(new[] { DetectionAccuracy.Exact, DetectionAccuracy.Likely });

        var filtered = await _accountant.GetTransfers(from, till, budget, DetectionAccuracy.Exact, CancellationToken.None);
        filtered.Unregistered.Should().ContainSingle();
        filtered.Unregistered.Single().Accuracy.Should().Be(DetectionAccuracy.Exact);

        // recorded transfers are not affected by the accuracy filter
        filtered.Recorded.Should().ContainSingle(t => t == recordedTransfer);
    }

    private TrackedBudget CreateBudget(params TransferCriterion[] transferCriteria)
    {
        _fixture.SetNamedParameter("owners", Enumerable.Repeat(_owner, 1));
        _fixture.SetNamedParameter("taggingCriteria", Enumerable.Empty<TaggingCriterion>());
        _fixture.SetNamedParameter("transferCriteria", (IEnumerable<TransferCriterion>)transferCriteria);
        var budget = _fixture.Create<TrackedBudget>();
        _storage.Budgets.Append([budget]);
        _fixture.ResetNamedParameter<IEnumerable<Owner>>("owners");
        _fixture.ResetNamedParameter<IEnumerable<TaggingCriterion>>("taggingCriteria");
        _fixture.ResetNamedParameter<IEnumerable<TransferCriterion>>("transferCriteria");
        return budget;
    }

    private static TrackedOperation CreateOperation(TrackedBudget budget, DateTime timestamp, decimal amount, string description) =>
        new(Guid.NewGuid(), timestamp, new Money(amount, Currency.Test), description, string.Empty, budget, [], null);

    private static TrackedTransfer CreateRecordedTransfer(TrackedBudget budget, DateTime startedAt, DateTime completedAt, decimal amount) =>
        new(
            CreateOperation(budget, startedAt, -amount, "source"),
            CreateOperation(budget, completedAt, amount, "sink"),
            "test transfer");

    private static TransferCriterion ParseCriterion(string condition, DetectionAccuracy accuracy)
    {
        var criterion = ReadableExpressionsParser.Default.ParseBinaryPredicate<TrackedOperation, TrackedOperation>(condition);
        criterion.IsSuccess.Should().BeTrue("criterion should be parseable");
        return new TransferCriterion(accuracy, $"transfer with {accuracy} accuracy", criterion.Value);
    }
}
