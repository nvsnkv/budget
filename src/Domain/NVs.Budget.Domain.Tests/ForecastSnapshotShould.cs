using FluentAssertions;
using NMoneys;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Entities.Operations;
using NVs.Budget.Domain.ValueObjects;
using NVs.Budget.Domain.ValueObjects.Criteria;

namespace NVs.Budget.Domain.Tests;

public class ForecastSnapshotShould
{
    private static readonly DateTime Jan1 = new(2024, 1, 1);
    private static readonly DateTime Jan10 = new(2024, 1, 10);
    private static readonly DateTime Jan20 = new(2024, 1, 20);
    private static readonly DateTime Feb1 = new(2024, 2, 1);
    private static readonly DateTime Feb10 = new(2024, 2, 10);
    private static readonly DateTime Mar1 = new(2024, 3, 1);
    private static readonly DateTime Apr1 = new(2024, 4, 1);
    private static readonly CurrencyIsoCode Currency = CurrencyIsoCode.EUR;

    [Fact]
    public void CaptureFlattenForecastEntriesIntoCells()
    {
        var forecast = CreateForecast(
            new[] { Rent(-100, Jan10), Rent(-100, Jan20), Food(-50, Jan10) },
            new[] { (Jan1, Feb1), (Feb1, Mar1) },
            new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-200m)) }),
            new Expectation("Food", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-50m)) }));

        var budgetId = Guid.NewGuid();
        var snapshot = ForecastSnapshot.Capture(forecast, budgetId, "January review", "Default criteria", NMoneys.Currency.Eur, Jan1, Mar1);

        snapshot.Id.Should().NotBe(Guid.Empty);
        snapshot.BudgetId.Should().Be(budgetId);
        snapshot.Name.Should().Be("January review");
        snapshot.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(10));
        snapshot.LogbookCriteriaName.Should().Be("Default criteria");
        snapshot.OutputCurrency.Should().Be(NMoneys.Currency.Eur);
        snapshot.From.Should().Be(Jan1);
        snapshot.Till.Should().Be(Mar1);

        snapshot.Cells.Should().HaveCount(4);
        var rentJanuary = snapshot.Cells.Single(c => c.TargetCriterion == "Rent" && c.From == Jan1);
        rentJanuary.Till.Should().Be(Feb1);
        rentJanuary.Expected.Should().Be(Euro(-200m));
        rentJanuary.Actual.Should().Be(Euro(-200m));
        rentJanuary.Deviation.Should().Be(Euro(0m));
        rentJanuary.IsMatched.Should().BeTrue();

        var foodFebruary = snapshot.Cells.Single(c => c.TargetCriterion == "Food" && c.From == Feb1);
        foodFebruary.Till.Should().Be(Mar1);
        foodFebruary.Expected.Should().BeNull();
        foodFebruary.Actual.Should().Be(Euro(0m));
        foodFebruary.Deviation.Should().BeNull();
        foodFebruary.IsMatched.Should().BeNull();
    }

    [Fact]
    public void RejectEmptyNamesOnCapture()
    {
        var forecast = CreateForecast(
            new[] { Rent(-100, Jan10) },
            new[] { (Jan1, Feb1) },
            new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-100m)) }));

        var act = () => ForecastSnapshot.Capture(forecast, Guid.NewGuid(), string.Empty, "Default criteria", null, Jan1, Feb1);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ReportDriftOfActualsOnComparison()
    {
        var expectation = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-200m)) });
        var snapshot = ForecastSnapshot.Capture(
            CreateForecast(new[] { Rent(-100, Jan10), Rent(-100, Jan20) }, new[] { (Jan1, Feb1) }, expectation),
            Guid.NewGuid(), "Before", "Default criteria", null, Jan1, Feb1);

        var current = CreateForecast(
            new[] { Rent(-100, Jan10), Rent(-150, Jan20) },
            new[] { (Jan1, Feb1) },
            new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-200m)) }));

        var comparison = snapshot.CompareTo(current);

        var cell = comparison.Cells.Should().ContainSingle().Subject;
        cell.TargetCriterion.Should().Be("Rent");
        cell.From.Should().Be(Jan1);
        cell.Till.Should().Be(Feb1);
        cell.PreviousExpected.Should().Be(Euro(-200m));
        cell.PreviousActual.Should().Be(Euro(-200m));
        cell.CurrentExpected.Should().Be(Euro(-200m));
        cell.CurrentActual.Should().Be(Euro(-250m));
        cell.ActualDrift.Should().Be(Euro(-50m));
        cell.WasMatched.Should().BeTrue();
        cell.IsMatched.Should().BeFalse();
    }

    [Fact]
    public void UseNullsForCellsMissingOnOneSide()
    {
        var previousExpectation = new Expectation("Rent", new[]
        {
            new ExpectedSpan(Jan1, Feb1, Euro(-200m)),
            new ExpectedSpan(Feb1, Mar1, Euro(-150m))
        });
        var snapshot = ForecastSnapshot.Capture(
            CreateForecast(new[] { Rent(-100, Jan10), Rent(-100, Jan20), Rent(-150, Feb10) }, new[] { (Jan1, Feb1), (Feb1, Mar1) }, previousExpectation),
            Guid.NewGuid(), "Before", "Default criteria", null, Jan1, Mar1);

        var currentExpectation = new Expectation("Rent", new[]
        {
            new ExpectedSpan(Jan1, Feb1, Euro(-200m)),
            new ExpectedSpan(Mar1, Apr1, Euro(-300m))
        });
        var current = CreateForecast(
            new[] { Rent(-100, Jan10), Rent(-100, Jan20), Rent(-150, Feb10) },
            new[] { (Jan1, Feb1), (Mar1, Apr1) },
            currentExpectation);

        var comparison = snapshot.CompareTo(current);

        comparison.Cells.Should().HaveCount(3);

        var removed = comparison.Cells.Single(c => c.From == Feb1);
        removed.PreviousExpected.Should().Be(Euro(-150m));
        removed.PreviousActual.Should().Be(Euro(-150m));
        removed.CurrentExpected.Should().BeNull();
        removed.CurrentActual.Should().BeNull();
        removed.ActualDrift.Should().BeNull();
        removed.WasMatched.Should().BeTrue();
        removed.IsMatched.Should().BeNull();

        var added = comparison.Cells.Single(c => c.From == Mar1);
        added.PreviousExpected.Should().BeNull();
        added.PreviousActual.Should().BeNull();
        added.CurrentExpected.Should().Be(Euro(-300m));
        added.CurrentActual.Should().Be(Euro(0m));
        added.ActualDrift.Should().BeNull();
        added.WasMatched.Should().BeNull();
        added.IsMatched.Should().BeFalse();

        var unchanged = comparison.Cells.Single(c => c.From == Jan1);
        unchanged.PreviousActual.Should().Be(Euro(-200m));
        unchanged.CurrentActual.Should().Be(Euro(-200m));
        unchanged.ActualDrift.Should().Be(Euro(0m));
    }

    private static Money Euro(decimal amount) => new(amount, Currency);

    private static Operation Rent(decimal amount, DateTime timestamp) => TestData.GenerateOperation(timestamp, Euro(amount), new Tag("rent"));

    private static Operation Food(decimal amount, DateTime timestamp) => TestData.GenerateOperation(timestamp, Euro(amount), new Tag("food"));

    private static Forecast CreateForecast(IReadOnlyCollection<Operation> operations, IReadOnlyList<(DateTime From, DateTime Till)> ranges, params Expectation[] expectations)
    {
        var rent = new TagBasedCriterion("Rent", new[] { new Tag("rent") }, TagBasedCriterionType.Including);
        var food = new TagBasedCriterion("Food", new[] { new Tag("food") }, TagBasedCriterionType.Including);
        var logbook = new CriteriaBasedLogbook(new UniversalCriterion("Everything", new[] { rent, food }));

        foreach (var operation in operations)
        {
            logbook.Register(operation).IsSuccess.Should().BeTrue();
        }

        var result = Forecast.Create(logbook, expectations, ranges);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }
}
