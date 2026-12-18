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
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Errors;
using NVs.Budget.Domain.ValueObjects.Criteria;
using NVs.Budget.Utilities.Expressions;
using NVs.Budget.Utilities.Testing;

namespace NVs.Budget.Application.Tests;

public class AccountantShould
{
    private static readonly DateTime Jan1 = new(2026, 1, 1);
    private static readonly DateTime Feb1 = new(2026, 2, 1);
    private static readonly DateTime Mar1 = new(2026, 3, 1);

    private readonly Fixture _fixture = new();
    private readonly Storage _storage = new();

    private readonly Owner _owner;

    private readonly Accountant _accountant;
    private readonly BudgetManager _budgetManager;

    public AccountantShould()
    {
        _fixture.Inject(LogbookCriteria.Universal);
        _fixture.Inject<IEnumerable<LogbookCriteria>>([LogbookCriteria.Universal]);
        _fixture.Inject<IEnumerable<Expectation>>([]);
        _owner = _fixture.Create<Owner>();
        var user = new Mock<IUser>();
        user.Setup(u => u.AsOwner()).Returns(_owner);

        _budgetManager = new BudgetManager(_storage.Budgets, user.Object);

        var duplicatesDetector = new DuplicatesDetector(DuplicatesDetectorOptions.Default);

        _accountant = new(
            _storage.Operations,
            _storage.Transfers,
            _storage.ForecastSnapshots,
            _storage.Budgets,
            _budgetManager,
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

    [Fact]
    public async Task PersistExpectationsForOwnedBudgets()
    {
        var budget = CreateBudget();
        var expectations = new[]
        {
            new Expectation("Rent", new[]
            {
                new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR)),
                new ExpectedSpan(Feb1, Mar1, new Money(-100m, CurrencyIsoCode.EUR), 10m)
            }, "monthly rent"),
            new Expectation("Food", new[] { new ExpectedSpan(Jan1, Mar1, new Money(-250m, CurrencyIsoCode.EUR)) })
        };

        var result = await _accountant.SetExpectations(budget, expectations, CancellationToken.None);
        result.IsSuccess.Should().BeTrue();

        var stored = await _storage.Budgets.Get(b => b.Id == budget.Id, CancellationToken.None);
        stored.Should().ContainSingle();
        stored.Single().Expectations.Should().BeEquivalentTo(expectations);

        var reloaded = (await _budgetManager.GetOwnedBudgets(CancellationToken.None)).Single(b => b.Id == budget.Id);
        reloaded.Expectations.Should().BeEquivalentTo(expectations);
    }

    [Fact]
    public async Task RefuseToSetExpectationsWithStaleBudgetVersion()
    {
        var budget = CreateBudget();
        var stale = new TrackedBudget(budget.Id, budget.Name, budget.Owners, budget.TaggingCriteria, budget.TransferCriteria, budget.LogbookCriteria)
        {
            Version = "stale-version"
        };

        var result = await _accountant.SetExpectations(
            stale,
            [new Expectation("Rent", [new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR))])],
            CancellationToken.None);

        result.IsFailed.Should().BeTrue("a stale budget version must be rejected instead of silently overwriting");
        result.Errors.Single().Message.Should().Contain("Version mismatch");

        var reloaded = (await _budgetManager.GetOwnedBudgets(CancellationToken.None)).Single(b => b.Id == budget.Id);
        reloaded.Expectations.Should().BeEmpty("stale updates must not be persisted");
    }

    [Fact]
    public async Task RefuseToSetExpectationsForForeignBudgets()
    {
        var foreignBudget = CreateForeignBudget();
        _storage.Budgets.Append([foreignBudget]);

        var result = await _accountant.SetExpectations(foreignBudget, [new Expectation("Rent", [new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR))])], CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Message.Should().Be("Budget with such Id does not exist!");
    }

    [Fact]
    public async Task FailToSetInvalidExpectations()
    {
        var budget = CreateBudget();
        var valid = new Expectation("Rent", [new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR))]);
        var invalid = (Expectation)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Expectation));

        var result = await _accountant.SetExpectations(budget, [valid, invalid], CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().OnlyContain(e => e is InvalidExpectationError);

        var reloaded = (await _budgetManager.GetOwnedBudgets(CancellationToken.None)).Single(b => b.Id == budget.Id);
        reloaded.Expectations.Should().BeEmpty("failed updates must not be persisted");
    }

    [Fact]
    public async Task SaveAndRemoveForecastSnapshots()
    {
        var budget = CreateBudget();
        var snapshot = CreateSnapshot(budget);

        var saved = await _accountant.SaveSnapshot(snapshot, CancellationToken.None);
        saved.IsSuccess.Should().BeTrue();
        saved.Value.Id.Should().Be(snapshot.Id);
        saved.Value.Name.Should().Be(snapshot.Name);

        var tracked = (TrackedForecastSnapshot)saved.Value;
        tracked.Version.Should().NotBeNullOrEmpty();

        var listed = await _storage.ForecastSnapshots.GetByBudgetId(budget.Id, CancellationToken.None);
        listed.Should().ContainSingle().Which.Should().BeEquivalentTo(tracked, o => o.ComparingByMembers<TrackedForecastSnapshot>());

        var stale = new TrackedForecastSnapshot(tracked.Id, tracked.BudgetId, tracked.Name, tracked.CreatedAt, tracked.LogbookCriteriaName, tracked.OutputCurrency, tracked.From, tracked.Till, tracked.Cells)
        {
            Version = "stale-version"
        };
        var failedRemoval = await _accountant.RemoveSnapshot(stale, CancellationToken.None);
        failedRemoval.IsFailed.Should().BeTrue();

        var removal = await _accountant.RemoveSnapshot(tracked, CancellationToken.None);
        removal.IsSuccess.Should().BeTrue();

        var remaining = await _storage.ForecastSnapshots.GetByBudgetId(budget.Id, CancellationToken.None);
        remaining.Should().BeEmpty();
    }

    [Fact]
    public async Task RefuseToSaveSnapshotsForForeignBudgets()
    {
        var foreignBudget = CreateForeignBudget();
        _storage.Budgets.Append([foreignBudget]);

        var result = await _accountant.SaveSnapshot(CreateSnapshot(foreignBudget), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Message.Should().Be("Budget with such Id does not exist!");
    }

    private TrackedBudget CreateForeignBudget()
    {
        _fixture.SetNamedParameter("owners", Enumerable.Repeat(_fixture.Create<Owner>(), 1));
        _fixture.SetNamedParameter("taggingCriteria", Enumerable.Empty<TaggingCriterion>());
        _fixture.SetNamedParameter("transferCriteria", (IEnumerable<TransferCriterion>)[]);
        var budget = _fixture.Create<TrackedBudget>();
        _fixture.ResetNamedParameter<IEnumerable<Owner>>("owners");
        _fixture.ResetNamedParameter<IEnumerable<TaggingCriterion>>("taggingCriteria");
        _fixture.ResetNamedParameter<IEnumerable<TransferCriterion>>("transferCriteria");
        return budget;
    }

    private static ForecastSnapshot CreateSnapshot(TrackedBudget budget)
    {
        var forecast = Forecast.Create(new CriteriaBasedLogbook(new UniversalCriterion("Everyone")), [], []);
        forecast.IsSuccess.Should().BeTrue("an empty forecast should be constructible");

        return ForecastSnapshot.Capture(
            forecast.Value,
            budget.Id,
            "test snapshot",
            "Everyone",
            Currency.Get(CurrencyIsoCode.EUR),
            Jan1,
            Mar1);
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
