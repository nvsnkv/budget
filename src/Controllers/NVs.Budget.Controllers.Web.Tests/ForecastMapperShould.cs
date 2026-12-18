using System.Text.Json;
using FluentAssertions;
using FluentResults;
using FluentResults.Extensions.FluentAssertions;
using NMoneys;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Controllers.Web.Models;
using NVs.Budget.Controllers.Web.Utils;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Errors;
using NVs.Budget.Domain.Entities.Operations;
using NVs.Budget.Utilities.Expressions;
using NVs.Budget.Utilities.Utc;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace NVs.Budget.Controllers.Web.Tests;

public class ForecastMapperShould
{
    private static readonly DateTime RangeFrom = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime RangeTill = new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SecondRangeTill = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ForecastMapper _mapper = new(new MoneyMapper());
    private readonly ReadableExpressionsParser _parser =
        ReadableExpressionsParser.Default.RegisterAdditionalTypes(typeof(TrackedOperation), typeof(Operation));

    [Fact]
    public void MapForecastTreeAndAttachCellsByDescriptionCaseInsensitively()
    {
        // Arrange
        var criteria = CreateSpendingCriteria();
        var logbook = new CriteriaBasedLogbook(criteria.GetCriterion());
        logbook.Register(Operation("Rent", -100m, new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc)));
        logbook.Register(Operation("Rent", -90m, new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc)));
        logbook.Register(Operation("Food", -50m, new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc)));

        // target typed with a different case than the criterion description
        var expectation = new Expectation(
            "RENT",
            [
                new ExpectedSpan(RangeFrom, RangeTill, new Money(-100m, CurrencyIsoCode.RUB)),
                new ExpectedSpan(RangeTill, SecondRangeTill, new Money(-80m, CurrencyIsoCode.RUB), 15m)
            ],
            "Fixed rent");

        var forecast = Forecast.Create(logbook, [expectation], [(RangeFrom, RangeTill), (RangeTill, SecondRangeTill)]);
        forecast.IsSuccess.Should().BeTrue();

        var ranges = new[]
        {
            new NamedRange("Jan", RangeFrom, RangeTill),
            new NamedRange("Feb", RangeTill, SecondRangeTill)
        };

        // Act
        var response = _mapper.ToResponse(logbook, forecast.Value, ranges, criteria);

        // Assert
        response.Ranges.Should().HaveCount(2);
        response.Ranges.Should().OnlyContain(r => r.From.Kind == DateTimeKind.Utc && r.Till.Kind == DateTimeKind.Utc);

        response.Rows.Should().ContainSingle().Which.Description.Should().Be("Spending");
        var root = response.Rows.Single();
        root.Note.Should().Be("Everything spent");
        root.Sum.Should().BeEquivalentTo(new MoneyResponse(-240m, "RUB"));
        root.Cells.Should().HaveCount(2);
        // no expectation targets the root node - actual only
        root.Cells.Should().OnlyContain(c => c.Expected == null && c.Deviation == null && c.IsMatched == null);
        root.Cells.ElementAt(0).Actual.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        root.Cells.ElementAt(1).Actual.Should().BeEquivalentTo(new MoneyResponse(-140m, "RUB"));

        root.Children.Should().HaveCount(2);
        var rent = root.Children.Single(c => c.Description == "Rent");
        rent.Note.Should().Be("Monthly rent");
        rent.Sum.Should().BeEquivalentTo(new MoneyResponse(-190m, "RUB"));
        rent.Cells.ElementAt(0).Actual.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        rent.Cells.ElementAt(0).Expected.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        rent.Cells.ElementAt(0).Deviation.Should().BeEquivalentTo(new MoneyResponse(0m, "RUB"));
        rent.Cells.ElementAt(0).IsMatched.Should().BeTrue();
        rent.Cells.ElementAt(1).Actual.Should().BeEquivalentTo(new MoneyResponse(-90m, "RUB"));
        rent.Cells.ElementAt(1).Expected.Should().BeEquivalentTo(new MoneyResponse(-80m, "RUB"));
        rent.Cells.ElementAt(1).Deviation.Should().BeEquivalentTo(new MoneyResponse(-10m, "RUB"));
        rent.Cells.ElementAt(1).IsMatched.Should().BeTrue();

        var food = root.Children.Single(c => c.Description == "Food");
        food.Sum.Should().BeEquivalentTo(new MoneyResponse(-50m, "RUB"));
        food.Cells.Should().HaveCount(2);
        food.Cells.Should().OnlyContain(c => c.Expected == null && c.Deviation == null && c.IsMatched == null);
        food.Cells.ElementAt(0).Actual.Should().BeEquivalentTo(new MoneyResponse(0m, "RUB"));
        food.Cells.ElementAt(1).Actual.Should().BeEquivalentTo(new MoneyResponse(-50m, "RUB"));
    }

    [Fact]
    public void MapForecastWarningsIntoResponse()
    {
        // Arrange
        var criteria = CreateSpendingCriteria();
        var logbook = new CriteriaBasedLogbook(criteria.GetCriterion());
        var expectation = new Expectation("NoSuchCriterion", [new ExpectedSpan(RangeFrom, RangeTill, new Money(1m, CurrencyIsoCode.RUB))]);

        var forecast = Forecast.Create(logbook, [expectation], [(RangeFrom, RangeTill)]);
        forecast.IsSuccess.Should().BeTrue();

        // Act
        var response = _mapper.ToResponse(logbook, forecast.Value, [new NamedRange("Jan", RangeFrom, RangeTill)], criteria,
            forecast.Reasons.Where(r => r is not IError).ToList());

        // Assert
        response.Warnings.Should().ContainSingle()
            .Which.Message.Should().Contain("Criterion targeted by an expectation was not found");
    }

    [Fact]
    public void RebuildSnapshotTreeFromBudgetCriteria()
    {
        // Arrange
        var budget = CreateBudget(CreateSpendingCriteria());
        var snapshot = CreateSnapshot(
            ("Rent", RangeFrom, RangeTill, -100m, -100m, 0m, true),
            ("Rent", RangeTill, SecondRangeTill, -80m, -90m, -10m, false),
            ("Food", RangeTill, SecondRangeTill, -40m, -50m, -10m, false));

        // Act
        var response = _mapper.ToResponse(snapshot, budget);

        // Assert
        response.Id.Should().Be(snapshot.Id);
        response.Version.Should().Be("snapshot-v3");
        response.LogbookCriteria.Should().Be("Spending");
        response.OutputCurrency.Should().Be("RUB");
        response.Ranges.Should().HaveCount(2);
        response.Ranges.Select(r => (r.From, r.Till)).Should().ContainInOrder((RangeFrom, RangeTill), (RangeTill, SecondRangeTill));
        response.Warnings.Should().BeEmpty();

        var root = response.Rows.Should().ContainSingle().Which;
        root.Description.Should().Be("Spending");
        root.Children.Should().HaveCount(2);

        var rent = root.Children.Single(c => c.Description == "Rent");
        rent.Description.Should().Be("Rent");
        rent.Sum.Should().BeEquivalentTo(new MoneyResponse(-190m, "RUB"));
        rent.Cells.ElementAt(0).Expected.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        rent.Cells.ElementAt(0).Actual.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        rent.Cells.ElementAt(0).IsMatched.Should().BeTrue();
        rent.Cells.ElementAt(1).Expected.Should().BeEquivalentTo(new MoneyResponse(-80m, "RUB"));
        rent.Cells.ElementAt(1).Actual.Should().BeEquivalentTo(new MoneyResponse(-90m, "RUB"));
        rent.Cells.ElementAt(1).Deviation.Should().BeEquivalentTo(new MoneyResponse(-10m, "RUB"));
        rent.Cells.ElementAt(1).IsMatched.Should().BeFalse();

        var food = root.Children.Single(c => c.Description == "Food");
        food.Sum.Should().BeEquivalentTo(new MoneyResponse(-50m, "RUB"));
        // no stored cell for the first range - zero actual, no expectation
        food.Cells.ElementAt(0).Actual.Should().BeEquivalentTo(new MoneyResponse(0m, "RUB"));
        food.Cells.ElementAt(0).Expected.Should().BeNull();
        food.Cells.ElementAt(1).Expected.Should().BeEquivalentTo(new MoneyResponse(-40m, "RUB"));
        food.Cells.ElementAt(1).Actual.Should().BeEquivalentTo(new MoneyResponse(-50m, "RUB"));
        food.Cells.ElementAt(1).IsMatched.Should().BeFalse();

        // the root is kept for structure only and aggregates its kept children
        root.Sum.Should().BeEquivalentTo(new MoneyResponse(-240m, "RUB"));
        root.Cells.ElementAt(0).Actual.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        root.Cells.ElementAt(1).Actual.Should().BeEquivalentTo(new MoneyResponse(-140m, "RUB"));
        root.Cells.Should().OnlyContain(c => c.Expected == null && c.IsMatched == null);
    }

    [Fact]
    public void RebuildSnapshotTreeWithDetachedRowForMissingTarget()
    {
        // Arrange
        var budget = CreateBudget(CreateSpendingCriteria());
        var snapshot = CreateSnapshot(
            ("Rent", RangeFrom, RangeTill, -100m, -100m, 0m, true),
            ("Removed criterion", RangeFrom, RangeTill, -5m, -4m, 1m, null));

        // Act
        var response = _mapper.ToResponse(snapshot, budget);

        // Assert
        response.Rows.Should().HaveCount(2);

        var detached = response.Rows.Single(r => r.Description == "Removed criterion");
        detached.Children.Should().BeEmpty();
        detached.Note.Should().BeNull();
        detached.Cells.Should().ContainSingle();
        detached.Cells.ElementAt(0).Expected.Should().BeEquivalentTo(new MoneyResponse(-5m, "RUB"));
        detached.Cells.ElementAt(0).Actual.Should().BeEquivalentTo(new MoneyResponse(-4m, "RUB"));
        detached.Cells.ElementAt(0).Deviation.Should().BeEquivalentTo(new MoneyResponse(1m, "RUB"));
        detached.Cells.ElementAt(0).IsMatched.Should().BeNull();
        detached.Sum.Should().BeEquivalentTo(new MoneyResponse(-4m, "RUB"));

        response.Warnings.Should().ContainSingle()
            .Which.Message.Should().Contain("Removed criterion");
    }

    [Fact]
    public void ReturnNullAggregatesInsteadOfDroppingForeignCurrencyLegs()
    {
        // Arrange: a snapshot captured without OutputCurrency where two criteria hold different currencies
        var budget = CreateBudget(CreateSpendingCriteria());
        var snapshot = new TrackedForecastSnapshot(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "mixed currencies",
            new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            "Spending",
            null,
            RangeFrom,
            SecondRangeTill,
            [
                new SnapshotCell("Rent", RangeFrom, RangeTill, new Money(-100m, CurrencyIsoCode.RUB), new Money(-100m, CurrencyIsoCode.RUB), Money.Zero(Currency.Rub), true),
                new SnapshotCell("Food", RangeTill, SecondRangeTill, new Money(-50m, CurrencyIsoCode.USD), new Money(-50m, CurrencyIsoCode.USD), Money.Zero(Currency.Usd), true)
            ])
        {
            Version = "snapshot-v1"
        };

        // Act
        var response = _mapper.ToResponse(snapshot, budget);

        // Assert: per-criterion rows keep their single-currency sums...
        var rent = response.Rows.Single().Children.Single(c => c.Description == "Rent");
        rent.Sum.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        var food = response.Rows.Single().Children.Single(c => c.Description == "Food");
        food.Sum.Should().BeEquivalentTo(new MoneyResponse(-50m, "USD"));

        // ...while the structural root - whose subtree now genuinely spans two currencies -
        // reports no aggregate at all instead of silently dropping the foreign-currency leg
        var root = response.Rows.Should().ContainSingle().Which;
        root.Sum.Should().BeNull("mixed-currency aggregates must not hide foreign legs");
        root.Cells.ElementAt(0).Actual.Should().BeNull();
        root.Cells.ElementAt(1).Actual.Should().BeNull();
    }

    [Fact]
    public void MapSnapshotComparisonWithWarnings()
    {
        // Arrange
        var snapshot = CreateSnapshot(("Rent", RangeFrom, RangeTill, -100m, -100m, 0m, true));
        var comparison = new ForecastComparison([]);
        var warning = new CriterionNotFoundWarning("Removed criterion");

        // Act
        var response = _mapper.ToResponse(snapshot, comparison, new IReason[] { warning });

        // Assert
        response.Warnings.Should().ContainSingle().Which.Should().BeSameAs(warning);
        _mapper.ToResponse(snapshot, comparison).Warnings.Should().BeEmpty();
    }

    [Fact]
    public void MapSnapshotComparisonWithPerCellCurrentValues()
    {
        // Arrange
        var snapshot = CreateSnapshot(("Rent", RangeFrom, RangeTill, -100m, -100m, 0m, true));
        var comparison = new ForecastComparison(
        [
            new ComparisonCell(
                "Rent",
                RangeFrom,
                RangeTill,
                new Money(-100m, CurrencyIsoCode.RUB),
                new Money(-100m, CurrencyIsoCode.RUB),
                new Money(-100m, CurrencyIsoCode.RUB),
                new Money(-120m, CurrencyIsoCode.RUB),
                new Money(-20m, CurrencyIsoCode.RUB),
                true,
                false),
            new ComparisonCell(
                "Rent",
                RangeTill,
                SecondRangeTill,
                null,
                null,
                new Money(-80m, CurrencyIsoCode.RUB),
                null,
                null,
                null,
                null)
        ]);

        // Act
        var response = _mapper.ToResponse(snapshot, comparison);

        // Assert
        response.SnapshotId.Should().Be(snapshot.Id);
        response.SnapshotName.Should().Be(snapshot.Name);
        response.SnapshotCreatedAt.Should().Be(snapshot.CreatedAt);

        var row = response.Rows.Should().ContainSingle().Which;
        row.Description.Should().Be("Rent");
        row.Cells.Should().HaveCount(2);

        var first = row.Cells.ElementAt(0);
        first.Range.From.Should().Be(RangeFrom);
        first.Range.Till.Should().Be(RangeTill);
        first.PreviousExpected.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        first.PreviousActual.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        first.CurrentExpected.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        first.CurrentActual.Should().BeEquivalentTo(new MoneyResponse(-120m, "RUB"));
        first.ActualDrift.Should().BeEquivalentTo(new MoneyResponse(-20m, "RUB"));
        first.WasMatched.Should().BeTrue();
        first.IsMatched.Should().BeFalse();

        var second = row.Cells.ElementAt(1);
        second.PreviousExpected.Should().BeNull();
        second.PreviousActual.Should().BeNull();
        second.CurrentExpected.Should().BeEquivalentTo(new MoneyResponse(-80m, "RUB"));
        second.CurrentActual.Should().BeNull();
        second.ActualDrift.Should().BeNull();
        second.WasMatched.Should().BeNull();
        second.IsMatched.Should().BeNull();
    }

    [Fact]
    public void ParseExpectationFromRequest()
    {
        // Arrange
        var request = new ExpectationModel(
            "Rent",
            "  ",
            [
                new ExpectedSpanModel(RangeFrom, RangeTill, new MoneyResponse(-100m, "RUB"), 10m),
                new ExpectedSpanModel(RangeTill, SecondRangeTill, new MoneyResponse(-80m, "RUB"))
            ]);

        // Act
        var result = _mapper.FromRequest(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var expectation = result.Value;
        expectation.TargetCriterion.Should().Be("Rent");
        expectation.Note.Should().BeNull();
        expectation.Spans.Should().HaveCount(2);
        expectation.Spans[0].Amount.Should().Be(new Money(-100m, CurrencyIsoCode.RUB));
        expectation.Spans[0].Tolerance.Should().Be(10m);
        expectation.Spans[0].From.Kind.Should().Be(DateTimeKind.Utc);
        expectation.Spans[1].Tolerance.Should().Be(0m);
    }

    [Fact]
    public void FailToParseExpectationWithInvalidPayload()
    {
        // missing target criterion
        var noTarget = _mapper.FromRequest(new ExpectationModel("", null, []));
        noTarget.Should().BeFailure();
        noTarget.Errors.Should().Contain(e => e.Message.Contains("Target criterion"));

        // unknown currency
        var badCurrency = _mapper.FromRequest(new ExpectationModel("Rent", null, [new ExpectedSpanModel(RangeFrom, RangeTill, new MoneyResponse(-100m, "NOPE"))]));
        badCurrency.Should().BeFailure();
        badCurrency.Errors.Should().Contain(e => e.Message.Contains("Invalid money value"));

        // inverted span bounds
        var invertedSpan = _mapper.FromRequest(new ExpectationModel("Rent", null, [new ExpectedSpanModel(RangeTill, RangeFrom, new MoneyResponse(-100m, "RUB"))]));
        invertedSpan.Should().BeFailure();
        invertedSpan.Errors.Should().Contain(e => e.Message.Contains("Span end"));

        // overlapping spans
        var overlapping = _mapper.FromRequest(new ExpectationModel("Rent", null,
        [
            new ExpectedSpanModel(RangeFrom, SecondRangeTill, new MoneyResponse(-100m, "RUB")),
            new ExpectedSpanModel(RangeTill, SecondRangeTill, new MoneyResponse(-80m, "RUB"))
        ]));
        overlapping.Should().BeFailure();
        overlapping.Errors.Should().Contain(e => e.Message.Contains("overlap"));

        // negative tolerance
        var negativeTolerance = _mapper.FromRequest(new ExpectationModel("Rent", null, [new ExpectedSpanModel(RangeFrom, RangeTill, new MoneyResponse(-100m, "RUB"), -1m)]));
        negativeTolerance.Should().BeFailure();
        negativeTolerance.Errors.Should().Contain(e => e.Message.Contains("Tolerance"));
    }

    [Fact]
    public void MapExpectationsOfBudgetWithVersion()
    {
        // Arrange
        var budget = CreateBudget(CreateSpendingCriteria());
        budget.SetExpectations([
            new Expectation("Rent", [new ExpectedSpan(RangeFrom, RangeTill, new Money(-100m, CurrencyIsoCode.RUB))], "note")
        ]);

        // Act
        var response = _mapper.ToResponse(budget);

        // Assert
        response.BudgetId.Should().Be(budget.Id);
        response.Version.Should().Be("budget-v1");
        response.Expectations.Should().ContainSingle();
        response.Expectations.Single().TargetCriterion.Should().Be("Rent");
        response.Expectations.Single().Note.Should().Be("note");
        response.Expectations.Single().Spans.Should().ContainSingle().Which.Tolerance.Should().Be(0m);
    }

    [Fact]
    public void RoundTripForecastModelsThroughJsonAndSerializeToYaml()
    {
        // Arrange - the same serializer configuration the YAML output formatter uses
        var yamlSerializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .Build();

        // the same options the JSON formatters use
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        jsonOptions.Converters.Add(new UtcDateTimeJsonConverter());
        jsonOptions.Converters.Add(new NullableUtcDateTimeJsonConverter());

        var updateRequest = new UpdateExpectationsRequest(Guid.NewGuid(), "budget-v2",
        [
            new ExpectationModel("Rent", "note", [new ExpectedSpanModel(RangeFrom, RangeTill, new MoneyResponse(-100.5m, "RUB"), 10m)])
        ]);
        var saveRequest = new SaveSnapshotRequest("January", RangeFrom, SecondRangeTill, "0 0 1 * *", "Spending", "RUB");

        // Act
        var updateJson = JsonSerializer.Serialize(updateRequest, jsonOptions);
        var saveJson = JsonSerializer.Serialize(saveRequest, jsonOptions);
        var updateRoundTripped = JsonSerializer.Deserialize<UpdateExpectationsRequest>(updateJson, jsonOptions);
        var saveRoundTripped = JsonSerializer.Deserialize<SaveSnapshotRequest>(saveJson, jsonOptions);

        var updateYaml = yamlSerializer.Serialize(updateRequest);
        var saveYaml = yamlSerializer.Serialize(saveRequest);

        // Assert
        updateRoundTripped.Should().BeEquivalentTo(updateRequest);
        saveRoundTripped.Should().BeEquivalentTo(saveRequest);

        updateYaml.Should().Contain("targetCriterion: Rent");
        updateYaml.Should().Contain("tolerance: 10");
        saveYaml.Should().Contain("name: January");
        saveYaml.Should().Contain("cronExpression: 0 0 1 * *");
    }

    private LogbookCriteria CreateSpendingCriteria() => new(
        "Spending",
        [
            new LogbookCriteria("Rent", null, null, null, null, Criteria("o => o.Description == \"Rent\""), null, note: "Monthly rent"),
            new LogbookCriteria("Food", null, null, null, null, Criteria("o => o.Description == \"Food\""), null)
        ],
        null,
        null,
        null,
        null,
        null,
        note: "Everything spent");

    private static TrackedBudget CreateBudget(LogbookCriteria criteria)
    {
        return new TrackedBudget(
            Guid.NewGuid(),
            "Test budget",
            [new Owner(Guid.NewGuid(), "Tester")],
            [],
            [],
            [criteria])
        {
            Version = "budget-v1"
        };
    }

    private static TrackedForecastSnapshot CreateSnapshot(params (string Target, DateTime From, DateTime Till, decimal? Expected, decimal Actual, decimal? Deviation, bool? IsMatched)[] cells)
    {
        return new TrackedForecastSnapshot(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "January snapshot",
            new DateTime(2026, 3, 1, 6, 0, 0, DateTimeKind.Utc),
            "Spending",
            null,
            RangeFrom,
            SecondRangeTill,
            cells.Select(c => new SnapshotCell(
                c.Target,
                c.From,
                c.Till,
                c.Expected.HasValue ? new Money(c.Expected.Value, CurrencyIsoCode.RUB) : null,
                new Money(c.Actual, CurrencyIsoCode.RUB),
                c.Deviation.HasValue ? new Money(c.Deviation.Value, CurrencyIsoCode.RUB) : null,
                c.IsMatched)))
        {
            Version = "snapshot-v3"
        };
    }

    private TrackedOperation Operation(string description, decimal amount, DateTime timestamp)
    {
        var budget = new NVs.Budget.Domain.Entities.Budgets.Budget(Guid.NewGuid(), "Test budget", [new Owner(Guid.NewGuid(), "Tester")]);
        return new TrackedOperation(
            Guid.NewGuid(),
            timestamp,
            new Money(amount, CurrencyIsoCode.RUB),
            description,
            string.Empty,
            budget,
            Enumerable.Empty<NVs.Budget.Domain.ValueObjects.Tag>(),
            null);
    }

    private ReadableExpression<Func<Operation, bool>> Criteria(string expression) =>
        _parser.ParseUnaryPredicate<Operation>(expression).Value;
}
