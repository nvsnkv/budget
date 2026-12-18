using FluentAssertions;
using NMoneys;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Entities.Operations;
using NVs.Budget.Domain.Errors;
using NVs.Budget.Domain.ValueObjects;
using NVs.Budget.Domain.ValueObjects.Criteria;

namespace NVs.Budget.Domain.Tests;

public class ForecastShould
{
    private static readonly DateTime Jan1 = new(2024, 1, 1);
    private static readonly DateTime Jan10 = new(2024, 1, 10);
    private static readonly DateTime Jan16 = new(2024, 1, 16);
    private static readonly DateTime Jan20 = new(2024, 1, 20);
    private static readonly DateTime Jan25 = new(2024, 1, 25);
    private static readonly DateTime Feb1 = new(2024, 2, 1);
    private static readonly DateTime Feb10 = new(2024, 2, 10);
    private static readonly DateTime Mar1 = new(2024, 3, 1);
    private static readonly CurrencyIsoCode Currency = CurrencyIsoCode.EUR;

    [Fact]
    public void MatchSpansEqualToActualSums()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10), Rent(-100, Jan20), Food(-50, Jan10));
        var expectation = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-200m)) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        var entry = result.Value.Entries.Should().ContainSingle().Subject;
        entry.TargetCriterion.Should().Be("Rent");
        var cell = entry.Cells.Should().ContainSingle().Subject;
        cell.From.Should().Be(Jan1);
        cell.Till.Should().Be(Feb1);
        cell.Expected.Should().Be(Euro(-200m));
        cell.Actual.Should().Be(Euro(-200m));
        cell.Deviation.Should().Be(Euro(0m));
        cell.IsMatched.Should().BeTrue();
    }

    [Fact]
    public void ReportMismatchWhenActualIsBeyondTolerance()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10), Rent(-100, Jan20));
        var expectation = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-250m), 10m) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        var cell = result.Value.Entries.Single().Cells.Single();
        cell.Deviation.Should().Be(Euro(50m));
        cell.IsMatched.Should().BeFalse();
    }

    [Fact]
    public void MatchWhenActualIsExactlyWithinTolerance()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10), Rent(-100, Jan20));
        var expectation = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-190m), 10m) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        var cell = result.Value.Entries.Single().Cells.Single();
        cell.Deviation.Should().Be(Euro(-10m));
        cell.IsMatched.Should().BeTrue();
    }

    [Fact]
    public void EvaluateTolerancesOfOverlappingSpansIndependently()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10), Rent(-100, Jan20), Rent(-50, Jan25));
        var firstHalf = new ExpectedSpan(Jan1, Jan16, Euro(-100m));
        var secondHalf = new ExpectedSpan(Jan16, Feb1, Euro(-160m), 10m);
        var expectation = new Expectation("Rent", new[] { firstHalf, secondHalf });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        var matchedCell = result.Value.Entries.Single().Cells.Single();
        matchedCell.Expected.Should().Be(Euro(-260m));
        matchedCell.Deviation.Should().Be(Euro(10m));
        matchedCell.IsMatched.Should().BeTrue();

        var stricter = new Expectation("Rent", new[] { firstHalf, new ExpectedSpan(Jan16, Feb1, Euro(-180m), 10m) });
        var stricterResult = Forecast.Create(logbook, new[] { stricter }, new[] { (Jan1, Feb1) });

        stricterResult.IsSuccess.Should().BeTrue();
        var mismatchedCell = stricterResult.Value.Entries.Single().Cells.Single();
        mismatchedCell.Expected.Should().Be(Euro(-280m));
        mismatchedCell.Deviation.Should().Be(Euro(30m));
        mismatchedCell.IsMatched.Should().BeFalse();
    }

    [Fact]
    public void AggregateExpectedOfSeveralExpectationsOnSameTarget()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10), Rent(-100, Jan20));
        var split = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-120m), 80m) });
        var rest = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-80m), 120m) });

        var result = Forecast.Create(logbook, new[] { split, rest }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        result.Value.Entries.Should().ContainSingle();
        var cell = result.Value.Entries.Single().Cells.Single();
        cell.Expected.Should().Be(Euro(-200m));
        cell.Deviation.Should().Be(Euro(0m));
        cell.IsMatched.Should().BeTrue();
    }

    [Fact]
    public void ReturnNullsForRangesWithoutSpans()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10), Rent(-100, Jan20), Rent(-150, Feb10));
        var expectation = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-200m)) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1), (Feb1, Mar1) });

        result.IsSuccess.Should().BeTrue();
        var cells = result.Value.Entries.Single().Cells;
        cells.Should().HaveCount(2);
        var february = cells.Last();
        february.From.Should().Be(Feb1);
        february.Till.Should().Be(Mar1);
        february.Expected.Should().BeNull();
        february.Actual.Should().Be(Euro(-150m));
        february.Deviation.Should().BeNull();
        february.IsMatched.Should().BeNull();
    }

    [Fact]
    public void WarnOnUnknownTargets()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10));
        var expectation = new Expectation("Groceries", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-200m)) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        result.Errors.Should().BeEmpty();
        result.Value.Entries.Should().BeEmpty();
        var warning = result.Reasons.Should().ContainSingle().Which.Should().BeOfType<CriterionNotFoundWarning>().Subject;
        warning.Metadata["targetCriterion"].Should().Be("Groceries");
    }

    [Fact]
    public void FailOnCurrencyMismatch()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10));
        var expectation = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, new Money(-200m, CurrencyIsoCode.USD)) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForecastCurrencyMismatchError>().Subject;
        error.Metadata["expected"].Should().Be(NMoneys.Currency.Eur);
        error.Metadata["actual"].Should().Be(NMoneys.Currency.Usd);
        var cell = result.ValueOrDefault.Entries.Single().Cells.Single();
        cell.IsMatched.Should().BeFalse();
    }

    [Fact]
    public void MatchTargetsCaseInsensitively()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10));
        var expectation = new Expectation("rEnT", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-100m)) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        result.Value.Entries.Should().ContainSingle().Which.TargetCriterion.Should().Be("rEnT");
        result.Value.Entries.Single().Cells.Single().IsMatched.Should().BeTrue();
    }

    [Fact]
    public void MatchRootCriterionOfLogbook()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10), Food(-50, Jan10));
        var expectation = new Expectation("Everything", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-150m)) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        var cell = result.Value.Entries.Single().Cells.Single();
        cell.Actual.Should().Be(Euro(-150m));
        cell.IsMatched.Should().BeTrue();
    }

    [Fact]
    public void TreatEmptyLogbookNodesAsZeroActuals()
    {
        var logbook = CreateLogbook(Rent(-100, Jan10));
        var expectation = new Expectation("Food", new[] { new ExpectedSpan(Jan1, Feb1, Euro(-50m)) });

        var result = Forecast.Create(logbook, new[] { expectation }, new[] { (Jan1, Feb1) });

        result.IsSuccess.Should().BeTrue();
        result.Errors.Should().BeEmpty();
        var cell = result.Value.Entries.Single().Cells.Single();
        cell.Expected.Should().Be(Euro(-50m));
        cell.Actual.Should().Be(Euro(0m));
        cell.Deviation.Should().Be(Euro(50m));
        cell.IsMatched.Should().BeFalse();
    }

    private static Money Euro(decimal amount) => new(amount, Currency);

    private static Operation Rent(decimal amount, DateTime timestamp) => TestData.GenerateOperation(timestamp, Euro(amount), new Tag("rent"));

    private static Operation Food(decimal amount, DateTime timestamp) => TestData.GenerateOperation(timestamp, Euro(amount), new Tag("food"));

    private static CriteriaBasedLogbook CreateLogbook(params Operation[] operations)
    {
        var rent = new TagBasedCriterion("Rent", new[] { new Tag("rent") }, TagBasedCriterionType.Including);
        var food = new TagBasedCriterion("Food", new[] { new Tag("food") }, TagBasedCriterionType.Including);
        var logbook = new CriteriaBasedLogbook(new UniversalCriterion("Everything", new[] { rent, food }));

        foreach (var operation in operations)
        {
            logbook.Register(operation).IsSuccess.Should().BeTrue();
        }

        return logbook;
    }
}
