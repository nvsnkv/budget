using AutoFixture;
using FluentAssertions;
using FluentAssertions.Execution;
using Moq;
using NMoneys;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Application.Contracts.Options;
using NVs.Budget.Application.Contracts.Queries;
using NVs.Budget.Application.Services.Accounting;
using NVs.Budget.Application.Services.Accounting.Duplicates;
using NVs.Budget.Application.Services.Accounting.Exchange;
using NVs.Budget.Application.Services.Accounting.Reckon;
using NVs.Budget.Application.Services.Accounting.Transfers;
using NVs.Budget.Application.Tests.Fakes;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Entities.Operations;
using NVs.Budget.Domain.Errors;
using NVs.Budget.Domain.ValueObjects;
using NVs.Budget.Domain.ValueObjects.Criteria;
using NVs.Budget.Infrastructure.ExchangeRates.Contracts;
using NVs.Budget.Infrastructure.Persistence.Contracts.Accounting;
using NVs.Budget.Utilities.Testing;

namespace NVs.Budget.Application.Tests;

public class ReckonerShould
{
    private readonly Fixture _fixture =new();
    private readonly Storage _storage = new();
    private readonly Mock<IExchangeRatesProvider> _ratesProvider = new();
    private readonly Reckoner _reckoner;
    private readonly ReckonerTestData _data;
    private readonly Owner _currentOwner;

    public ReckonerShould()
    {
        _fixture.Customizations.Add(new ReadableExpressionsBuilder());
        _fixture.Inject(LogbookCriteria.Universal);
        _fixture.Inject<IEnumerable<LogbookCriteria>>([LogbookCriteria.Universal]);
        _fixture.Inject<IEnumerable<Expectation>>([]);
        _currentOwner = _fixture.Create<Owner>();
        Mock<IUser> user = new();
        user.Setup(u => u.AsOwner()).Returns(_currentOwner);


        var converter = new MoneyConverter(new Mock<IExchangeRatesRepository>().Object, _ratesProvider.Object, user.Object);
        var manager = new BudgetManager(_storage.Budgets, user.Object);

        _reckoner = new Reckoner(
            _storage.Operations,
            _storage.Transfers,
            _storage.ForecastSnapshots,
            converter,
            new DuplicatesDetector(DuplicatesDetectorOptions.Default),
            manager);

        _data = new ReckonerTestData(_currentOwner, 2, 4, 6);
        _storage.Budgets.Append(_data.AllBudgets);
        _storage.Operations.Append(_data.AllTransactions);

    }

    [Fact]
    public async Task ReturnOnlyAccessibleTransactionsThatMatchesQuery()
    {
        var filterIds = _data.AllTransactions.Select((t, i) => i % 2 == 0 ? t : null)
            .Where(t => t is not null)
            .Select(t => t!.Id)
            .ToList();

        var query = new OperationQuery(t => filterIds.Contains(t.Id));
        var expectedTransactions = _data.OwnedTransactions.Where(query.Conditions!.Compile()).ToList();

        var actual = await _reckoner.GetOperations(query, CancellationToken.None).ToListAsync();

        actual.Should().BeEquivalentTo(expectedTransactions);
        actual.Select(a => a.Budget).Should().AllSatisfy(a => a.Owners.Contains(_currentOwner).Should().BeTrue());
    }

    [Fact]
    public async Task CreateLogbookOnlyFromAccessibleTransactionsThatMatchesCriteria()
    {
        var filterIds = _data.AllTransactions.Select((t, i) => i % 2 == 0 ? t : null)
            .Where(t => t is not null)
            .Select(t => t!.Id)
            .ToList();

        var expectedCurrency = _fixture.Create<Currency>();
        var rate = 1.25m;
        _ratesProvider
            .Setup(p => p.Get(It.IsAny<DateTime>(), It.IsAny<Currency>(), expectedCurrency, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExchangeRate(DateTime.Today, Currency.Xxx, expectedCurrency, rate));

        var query = new LogbookQuery(LogbookCriterion: new UniversalCriterion("Everyone"),OutputCurrency: expectedCurrency, t => filterIds.Contains(t.Id));
        var expectedTransactions = _data.OwnedTransactions.Where(query.Conditions!.Compile()).ToList();

        var logbook = await _reckoner.GetLogbook(query, CancellationToken.None);
        logbook.Operations.Select(t => t.Id).Should().BeEquivalentTo(expectedTransactions.Select(t => t.Id));
        logbook.Operations.Should().AllSatisfy(t => t.Amount.GetCurrency().Should().Be(expectedCurrency));
    }

    [Fact]
    public async Task ConvertCurrenciesIfRequested()
    {
        var expectedCurrency = _fixture.Create<Currency>();
        var rate = 1.25m;
        _ratesProvider
            .Setup(p => p.Get(It.IsAny<DateTime>(), It.IsAny<Currency>(), expectedCurrency, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExchangeRate(DateTime.Today, Currency.Xxx, expectedCurrency, rate));
        var expectedAmounts = _data.OwnedTransactions
            .OrderBy(t => t.Id)
            .Select(t => t.Amount.GetCurrency() == expectedCurrency ? t.Amount.Amount : t.Amount.Amount * rate)
            .ToList();

        var actual = await _reckoner.GetOperations(new OperationQuery(OutputCurrency: expectedCurrency), CancellationToken.None).ToListAsync();
        actual.Should().AllSatisfy(t => t.Amount.GetCurrency().Should().Be(expectedCurrency));
        actual.OrderBy(t => t.Id).Select(t => t.Amount.Amount).Should().BeEquivalentTo(expectedAmounts);
    }

    [Fact]
    public async Task ExcludeTransfersIfRequestedAndReplaceThemWithVirtualTransactions()
    {
        var accessibleTransferWithFee = new TrackedTransfer(_data.OwnedTransactions.First().TagSource(), _data.OwnedTransactions.Last().TagSink(), new Money(-5, _data.OwnedTransactions.First().Amount.CurrencyCode), _fixture.Create<string>());
        var accessibleTransferWithoutFee = new TrackedTransfer(_data.OwnedTransactions.Skip(1).First().TagSource(), _data.OwnedTransactions.Reverse().Skip(1).First().TagSink(), Money.Zero(), _fixture.Create<string>());
        var inaccessibleTransfer = new TrackedTransfer(_data.OwnedTransactions.Skip(2).First().TagSource(), _data.NotOwnedTransactions.Last().TagSink(), Money.Zero(), _fixture.Create<string>());

        _storage.Transfers.Append(new[] {accessibleTransferWithFee, inaccessibleTransfer, accessibleTransferWithoutFee});

        var actual = await _reckoner.GetOperations(new OperationQuery(ExcludeTransfers: true), CancellationToken.None).ToListAsync();

        using var scope = new AssertionScope
        {
            FormattingOptions = { MaxLines = 100000, MaxDepth = 2 }
        };

        actual.Should().NotContain(accessibleTransferWithFee.Cast<TrackedOperation>());
        actual.Should().NotContain(accessibleTransferWithoutFee.Cast<TrackedOperation>());
        actual.Should().Contain(inaccessibleTransfer.Where(t => t.Budget.Owners.Contains(_currentOwner)).Cast<TrackedOperation>());
        actual.Should().NotContain(inaccessibleTransfer.Where(t => !t.Budget.Owners.Contains(_currentOwner)).Cast<TrackedOperation>());
        actual.Any(a =>CheckIfTheSameTransactions(a, accessibleTransferWithFee.AsOperation())).Should().BeTrue();
        actual.Any(a => CheckIfTheSameTransactions(a, inaccessibleTransfer.AsOperation())).Should().BeFalse();
        actual.Any(a => CheckIfTheSameTransactions(a, accessibleTransferWithoutFee.AsOperation())).Should().BeFalse();
    }

    [Fact]
    public async Task DetectDuplicates()
    {
        _storage.Operations.Append(Enumerable.Repeat(_data.OwnedTransactions[0], 3));
        _storage.Operations.Append(Enumerable.Repeat(_data.OwnedTransactions[^1], 2));
        _storage.Operations.Append(Enumerable.Repeat(_data.NotOwnedTransactions[^1], 2));

        var duplicates = await _reckoner.GetDuplicates(_ => true, CancellationToken.None);
        duplicates.Should().HaveCount(2);
        foreach (var duplicate in duplicates)
        {
            if (duplicate.First() == _data.OwnedTransactions[0])
            {
                duplicate.Should().HaveCount(4);
                duplicate.Should().AllBeEquivalentTo(_data.OwnedTransactions[0]);
            }
            else
            {
                duplicate.Should().HaveCount(3);
                duplicate.Should().AllBeEquivalentTo(_data.OwnedTransactions[^1]);
            }
        }

    }

    [Fact]
    public async Task MatchExpectationsAgainstActualOperations()
    {
        var budget = _data.OwnedBudgets.First();
        _storage.Operations.Append([
            CreateOperation(budget, new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc), -100m, "rent"),
            CreateOperation(budget, new DateTime(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc), -90m, "rent")
        ]);

        var expectation = new Expectation("Everyone", new[]
        {
            new ExpectedSpan(new DateTime(2026, 1, 1), new DateTime(2026, 2, 1), new Money(-100m, CurrencyIsoCode.EUR)),
            new ExpectedSpan(new DateTime(2026, 2, 1), new DateTime(2026, 3, 1), new Money(-100m, CurrencyIsoCode.EUR), 5m)
        });

        var query = new ForecastQuery(
            new UniversalCriterion("Everyone"),
            [expectation],
            [(new DateTime(2026, 1, 1), new DateTime(2026, 2, 1)), (new DateTime(2026, 2, 1), new DateTime(2026, 3, 1))],
            Conditions: t => t.Description == "rent");

        var result = await _reckoner.GetForecast(query, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var entry = result.Value.Entries.Should().ContainSingle().Subject;
        entry.Cells.Should().HaveCount(2);

        var january = entry.Cells[0];
        january.Expected.Should().Be(new Money(-100m, CurrencyIsoCode.EUR));
        january.Actual.Should().Be(new Money(-100m, CurrencyIsoCode.EUR));
        january.Deviation.Should().Be(Money.Zero(Currency.Eur));
        january.IsMatched.Should().BeTrue();

        var february = entry.Cells[1];
        february.Expected.Should().Be(new Money(-100m, CurrencyIsoCode.EUR));
        february.Actual.Should().Be(new Money(-90m, CurrencyIsoCode.EUR));
        february.Deviation.Should().Be(new Money(10m, CurrencyIsoCode.EUR));
        february.IsMatched.Should().BeFalse("actual deviates by 10 which is beyond the tolerance of 5");
    }

    [Fact]
    public async Task WarnAboutExpectationsTargetingUnknownCriteria()
    {
        var query = new ForecastQuery(
            new UniversalCriterion("Everyone"),
            [new Expectation("NoSuchCriterion", [new ExpectedSpan(new DateTime(2026, 1, 1), new DateTime(2026, 2, 1), new Money(-100m, CurrencyIsoCode.EUR))])],
            [(new DateTime(2026, 1, 1), new DateTime(2026, 2, 1))]);

        var result = await _reckoner.GetForecast(query, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Entries.Should().BeEmpty();
        result.Reasons.Should().ContainSingle().Which.Should().BeOfType<CriterionNotFoundWarning>();
    }

    [Fact]
    public async Task ListAndLoadSnapshotsForOwnedBudgetsOnly()
    {
        var budget = _data.OwnedBudgets.First();
        var foreignBudget = new TrackedBudget(Guid.NewGuid(), "foreign", _data.OwnedBudgets.First().Owners.Except([_currentOwner]), [], [], [LogbookCriteria.Universal]);
        var snapshot = (await _storage.ForecastSnapshots.Register(new ForecastSnapshot(
            Guid.NewGuid(), budget.Id, "test snapshot", DateTime.UtcNow, "Everyone", Currency.Get(CurrencyIsoCode.EUR),
            new DateTime(2026, 1, 1), new DateTime(2026, 3, 1),
            [new SnapshotCell("Everyone", new DateTime(2026, 1, 1), new DateTime(2026, 2, 1), new Money(-100m, CurrencyIsoCode.EUR), Money.Zero(Currency.Eur), null, true)]), CancellationToken.None)).Value;
        var foreignSnapshot = (await _storage.ForecastSnapshots.Register(new ForecastSnapshot(
            Guid.NewGuid(), foreignBudget.Id, "foreign snapshot", DateTime.UtcNow, "Everyone", null,
            new DateTime(2026, 1, 1), new DateTime(2026, 3, 1), []), CancellationToken.None)).Value;

        var listed = await _reckoner.GetSnapshots(budget.Id, CancellationToken.None);
        listed.Should().ContainSingle().Which.Id.Should().Be(snapshot.Id);

        var loaded = await _reckoner.GetSnapshot(snapshot.Id, CancellationToken.None);
        loaded.IsSuccess.Should().BeTrue();
        loaded.Value.Should().BeEquivalentTo(snapshot, o => o.ComparingByMembers<ForecastSnapshot>());

        var foreign = await _reckoner.GetSnapshot(foreignSnapshot.Id, CancellationToken.None);
        foreign.IsFailed.Should().BeTrue("snapshots of budgets owned by others must not be accessible");

        var foreignListing = await _reckoner.GetSnapshots(foreignBudget.Id, CancellationToken.None);
        foreignListing.Should().BeEmpty("budgets owned by others must not expose their snapshots");
    }

    [Fact]
    public void ScopeForecastQueriesToRequestedBudgetAndWindow()
    {
        var budget = _data.OwnedBudgets.First();
        var otherBudget = _data.OwnedBudgets.Last();
        budget.SetExpectations([new Expectation("Rent",
        [
            // deliberately crosses the range start: the window must be expanded to cover it
            new ExpectedSpan(new DateTime(2025, 12, 20), new DateTime(2026, 1, 15), new Money(-100m, CurrencyIsoCode.EUR))
        ])]);

        var ranges = new[] { (new DateTime(2026, 1, 1), new DateTime(2026, 2, 1)) };

        var query = ForecastQuery.ForBudget(budget, new UniversalCriterion("Everyone"), ranges);

        query.Ranges.Should().BeEquivalentTo(ranges);
        query.Expectations.Should().BeEquivalentTo(budget.Expectations);

        var conditions = query.Conditions.Should().NotBeNull().And.Subject.As<System.Linq.Expressions.Expression<Func<TrackedOperation, bool>>>().Compile();

        var inWindow = CreateOperation(budget, new DateTime(2026, 1, 5), -100m, "rent");
        var foreignBudgetOp = CreateOperation(otherBudget, new DateTime(2026, 1, 5), -100m, "rent");
        var outsideWindow = CreateOperation(budget, new DateTime(2026, 2, 5), -100m, "rent");
        var insideSpanBeforeRange = CreateOperation(budget, new DateTime(2025, 12, 22), -100m, "rent");

        conditions(inWindow).Should().BeTrue();
        conditions(foreignBudgetOp).Should().BeFalse("operations of other budgets must not leak into the forecast");
        conditions(outsideWindow).Should().BeFalse();
        conditions(insideSpanBeforeRange).Should().BeTrue("the window must cover expectation spans crossing range bounds");
    }

    private static TrackedOperation CreateOperation(TrackedBudget budget, DateTime timestamp, decimal amount, string description) =>
        new(Guid.NewGuid(), timestamp, new Money(amount, CurrencyIsoCode.EUR), description, string.Empty, budget, [], null);

    private bool CheckIfTheSameTransactions(Operation left, Operation right)
    {
        return left.Amount == right.Amount
               && left.Description == right.Description
               && left.Timestamp == right.Timestamp
               && left.Budget == right.Budget;
    }
}
