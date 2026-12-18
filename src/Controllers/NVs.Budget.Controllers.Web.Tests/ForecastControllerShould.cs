using FluentAssertions;
using FluentResults;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NMoneys;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Application.Contracts.UseCases.Budgets;
using NVs.Budget.Application.Contracts.UseCases.Forecasting;
using NVs.Budget.Application.Contracts.UseCases.Operations;
using NVs.Budget.Controllers.Web.Controllers;
using NVs.Budget.Controllers.Web.Models;
using NVs.Budget.Controllers.Web.Utils;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Entities.Operations;
using NVs.Budget.Utilities.Expressions;

namespace NVs.Budget.Controllers.Web.Tests;

public class ForecastControllerShould
{
    private static readonly DateTime JanuaryFirst = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime FebruaryFirst = new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime MarchFirst = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ReadableExpressionsParser _parser =
        ReadableExpressionsParser.Default.RegisterAdditionalTypes(typeof(TrackedOperation), typeof(Operation));

    [Fact]
    public async Task ExpandCronIntoNamedRanges()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);
        var controller = CreateController(mediator.Object);

        var actionResult = await controller.GetRanges(budget.Id, JanuaryFirst, MarchFirst, "0 0 1 * *", CancellationToken.None);

        var ok = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        var ranges = ok.Value.Should().BeAssignableTo<IReadOnlyCollection<NamedRangeResponse>>().Subject;
        ranges.Should().HaveCount(2);
        ranges.First().From.Should().Be(JanuaryFirst);
        ranges.First().Till.Should().Be(FebruaryFirst);
    }

    [Fact]
    public async Task ReturnBadRequestFromRangesOnInvalidCron()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);
        var controller = CreateController(mediator.Object);

        var actionResult = await controller.GetRanges(budget.Id, JanuaryFirst, MarchFirst, "not a cron", CancellationToken.None);
        actionResult.Should().BeOfType<BadRequestObjectResult>();

        actionResult = await controller.GetRanges(budget.Id, null, MarchFirst, "0 0 1 * *", CancellationToken.None);
        actionResult.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task ReturnExpectationsWithBudgetVersion()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        budget.SetExpectations([new Expectation("Rent", [new ExpectedSpan(JanuaryFirst, FebruaryFirst, new Money(-100m, CurrencyIsoCode.RUB))], "note")]);
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);
        var controller = CreateController(mediator.Object);

        var actionResult = await controller.GetExpectations(budget.Id, CancellationToken.None);

        var ok = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<ExpectationsResponse>().Subject;
        response.BudgetId.Should().Be(budget.Id);
        response.Version.Should().Be("budget-v1");
        response.Expectations.Should().ContainSingle().Which.TargetCriterion.Should().Be("Rent");
    }

    [Fact]
    public async Task ReplaceExpectationsAndSendCommandWithParsedValues()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);

        SetExpectationsCommand? capturedCommand = null;
        mediator.Setup(m => m.Send(It.IsAny<IRequest<Result>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Result>, CancellationToken>((request, _) => capturedCommand = request as SetExpectationsCommand)
            .ReturnsAsync(Result.Ok());

        var controller = CreateController(mediator.Object);
        var request = new UpdateExpectationsRequest(budget.Id, "budget-v2",
        [
            new ExpectationModel("Rent", "note",
            [
                new ExpectedSpanModel(JanuaryFirst, FebruaryFirst, new MoneyResponse(-100m, "RUB"), 10m)
            ])
        ]);

        var actionResult = await controller.UpdateExpectations(budget.Id, request, CancellationToken.None);

        actionResult.Should().BeOfType<NoContentResult>();
        capturedCommand.Should().NotBeNull();
        capturedCommand!.Budget.Should().BeSameAs(budget);
        capturedCommand.Budget.Version.Should().Be("budget-v2");
        capturedCommand.Expectations.Should().ContainSingle();
        capturedCommand.Expectations.Single().TargetCriterion.Should().Be("Rent");
        capturedCommand.Expectations.Single().Note.Should().Be("note");
        capturedCommand.Expectations.Single().Spans.Should().ContainSingle();
        capturedCommand.Expectations.Single().Spans.Single().Amount.Should().Be(new Money(-100m, CurrencyIsoCode.RUB));
        capturedCommand.Expectations.Single().Spans.Single().Tolerance.Should().Be(10m);
        budget.Expectations.Should().ContainSingle().Which.TargetCriterion.Should().Be("Rent");
    }

    [Fact]
    public async Task ReturnBadRequestFromUpdateExpectationsOnInvalidPayload()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);
        var controller = CreateController(mediator.Object);

        // budgetId mismatch
        var mismatch = await controller.UpdateExpectations(budget.Id,
            new UpdateExpectationsRequest(Guid.NewGuid(), "v", []), CancellationToken.None);
        mismatch.Should().BeOfType<BadRequestObjectResult>();

        // empty target criterion
        var noTarget = await controller.UpdateExpectations(budget.Id,
            new UpdateExpectationsRequest(budget.Id, "v", [new ExpectationModel("", null, [])]), CancellationToken.None);
        noTarget.Should().BeOfType<BadRequestObjectResult>();

        // unknown currency
        var badCurrency = await controller.UpdateExpectations(budget.Id,
            new UpdateExpectationsRequest(budget.Id, "v",
            [
                new ExpectationModel("Rent", null, [new ExpectedSpanModel(JanuaryFirst, FebruaryFirst, new MoneyResponse(-100m, "NOPE"))])
            ]), CancellationToken.None);
        badCurrency.Should().BeOfType<BadRequestObjectResult>();

        mediator.Verify(m => m.Send(It.IsAny<SetExpectationsCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BuildForecastQueryWithExpandedRangesAndMapWarnings()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        budget.SetExpectations(
        [
            new Expectation("NoSuchCriterion", [new ExpectedSpan(JanuaryFirst, FebruaryFirst, new Money(-5m, CurrencyIsoCode.RUB))]),
            new Expectation("Rent",
            [
                new ExpectedSpan(JanuaryFirst, FebruaryFirst, new Money(-100m, CurrencyIsoCode.RUB)),
                new ExpectedSpan(FebruaryFirst, MarchFirst, new Money(-80m, CurrencyIsoCode.RUB), 15m)
            ])
        ]);
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);

        var logbook = CreateLogbook();

        CalcOperationsStatisticsQuery? capturedStatsQuery = null;
        mediator.Setup(m => m.Send(It.IsAny<IRequest<Result<CriteriaBasedLogbook>>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Result<CriteriaBasedLogbook>>, CancellationToken>((request, _) => capturedStatsQuery = request as CalcOperationsStatisticsQuery)
            .ReturnsAsync(Result.Ok<CriteriaBasedLogbook>(logbook));

        GetForecastQuery? capturedForecastQuery = null;
        mediator.Setup(m => m.Send(It.IsAny<IRequest<Result<Forecast>>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Result<Forecast>>, CancellationToken>((request, _) => capturedForecastQuery = request as GetForecastQuery)
            .ReturnsAsync(() => Forecast.Create(logbook, capturedForecastQuery!.Budget.Expectations, capturedForecastQuery.Ranges));

        var controller = CreateController(mediator.Object);

        // Act
        var actionResult = await controller.GetForecast(
            budget.Id,
            JanuaryFirst,
            MarchFirst,
            "0 0 1 * *",
            "spending",
            "USD",
            CancellationToken.None);

        // Assert
        var ok = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<ForecastResponse>().Subject;

        capturedForecastQuery.Should().NotBeNull();
        capturedForecastQuery!.Budget.Should().BeSameAs(budget);
        capturedForecastQuery.LogbookCriterion.Description.Should().Be("Spending");
        capturedForecastQuery.OutputCurrency.Should().Be(Currency.Get("USD"));
        capturedForecastQuery.Ranges.Should().Equal([(JanuaryFirst, FebruaryFirst), (FebruaryFirst, MarchFirst)]);

        capturedStatsQuery.Should().NotBeNull();
        capturedStatsQuery!.OutputCurrency.Should().Be(Currency.Get("USD"));
        capturedStatsQuery.ExcludeTransfers.Should().BeTrue();

        response.Ranges.Should().HaveCount(2);
        var root = response.Rows.Should().ContainSingle().Which;
        root.Description.Should().Be("Spending");
        root.Children.Should().HaveCount(2);

        var rent = root.Children.Single(c => c.Description == "Rent");
        rent.Cells.ElementAt(0).Expected.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        rent.Cells.ElementAt(0).IsMatched.Should().BeTrue();
        rent.Cells.ElementAt(1).Expected.Should().BeEquivalentTo(new MoneyResponse(-80m, "RUB"));

        response.Warnings.Should().ContainSingle()
            .Which.Message.Should().Contain("Criterion targeted by an expectation was not found");
    }

    [Fact]
    public async Task ReturnBadRequestFromForecastWhenWindowIsUnbounded()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget(); // no expectations
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);
        var controller = CreateController(mediator.Object);

        var actionResult = await controller.GetForecast(budget.Id, null, null, null, null, null, CancellationToken.None);
        actionResult.Should().BeOfType<BadRequestObjectResult>();

        // unknown logbook criteria
        var unknownCriteria = await controller.GetForecast(budget.Id, JanuaryFirst, MarchFirst, null, "nope", null, CancellationToken.None);
        unknownCriteria.Should().BeOfType<BadRequestObjectResult>();

        mediator.Verify(m => m.Send(It.IsAny<GetForecastQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveSnapshotAndReturnCreatedResponseWithVersion()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);

        SaveForecastSnapshotCommand? capturedCommand = null;
        mediator.Setup(m => m.Send(It.IsAny<IRequest<Result<ForecastSnapshot>>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Result<ForecastSnapshot>>, CancellationToken>((request, _) => capturedCommand = request as SaveForecastSnapshotCommand)
            .ReturnsAsync(Result.Ok<ForecastSnapshot>(CreateTrackedSnapshot(budget.Id)));

        var controller = CreateController(mediator.Object);
        var request = new SaveSnapshotRequest("January", JanuaryFirst, MarchFirst, "0 0 1 * *", "spending", null);

        // Act
        var actionResult = await controller.SaveSnapshot(budget.Id, request, CancellationToken.None);

        // Assert
        var created = actionResult.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.ActionName.Should().Be(nameof(ForecastController.GetSnapshot));
        var response = created.Value.Should().BeOfType<SnapshotResponse>().Subject;
        response.Version.Should().Be("snapshot-v3");
        response.Rows.Should().ContainSingle().Which.Children.Should().ContainSingle();

        capturedCommand.Should().NotBeNull();
        capturedCommand!.Budget.Should().BeSameAs(budget);
        capturedCommand.Name.Should().Be("January");
        capturedCommand.LogbookCriterion.Description.Should().Be("Spending");
        capturedCommand.OutputCurrency.Should().BeNull();
        capturedCommand.From.Should().Be(JanuaryFirst);
        capturedCommand.Till.Should().Be(MarchFirst);
        capturedCommand.Ranges.Should().Equal([(JanuaryFirst, FebruaryFirst), (FebruaryFirst, MarchFirst)]);
    }

    [Fact]
    public async Task ListSnapshotsWithVersions()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);

        var snapshot = CreateTrackedSnapshot(budget.Id);
        mediator.Setup(m => m.Send(It.IsAny<ListForecastSnapshotsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([snapshot]);

        var controller = CreateController(mediator.Object);

        var actionResult = await controller.ListSnapshots(budget.Id, CancellationToken.None);

        var ok = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        var items = ok.Value.Should().BeAssignableTo<IReadOnlyCollection<SnapshotListItemResponse>>().Subject;
        items.Should().ContainSingle()
            .Which.Should().Match<SnapshotListItemResponse>(i =>
                i.Id == snapshot.Id && i.Name == snapshot.Name && i.Version == "snapshot-v3");
    }

    [Fact]
    public async Task GetSnapshotRebuildRowsAndExposeVersion()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);

        var snapshot = CreateTrackedSnapshot(budget.Id);
        mediator.Setup(m => m.Send(It.IsAny<GetForecastSnapshotQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<ForecastSnapshot>(snapshot));

        var controller = CreateController(mediator.Object);

        var actionResult = await controller.GetSnapshot(budget.Id, snapshot.Id, CancellationToken.None);

        var ok = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<SnapshotResponse>().Subject;
        response.Id.Should().Be(snapshot.Id);
        response.Version.Should().Be("snapshot-v3");
        response.LogbookCriteria.Should().Be("Spending");
        var root = response.Rows.Should().ContainSingle().Which;
        root.Description.Should().Be("Spending");
        root.Children.Should().ContainSingle().Which.Description.Should().Be("Rent");
    }

    [Fact]
    public async Task ReturnNotFoundFromGetSnapshotWhenSnapshotDoesNotExist()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);
        mediator.Setup(m => m.Send(It.IsAny<GetForecastSnapshotQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Fail<ForecastSnapshot>("Snapshot not found"));

        var controller = CreateController(mediator.Object);

        var actionResult = await controller.GetSnapshot(budget.Id, Guid.NewGuid(), CancellationToken.None);
        actionResult.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task RemoveSnapshotWithVersionFromQuery()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);

        var snapshot = CreateTrackedSnapshot(budget.Id);
        mediator.Setup(m => m.Send(It.IsAny<GetForecastSnapshotQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<ForecastSnapshot>(snapshot));

        RemoveForecastSnapshotCommand? capturedCommand = null;
        mediator.Setup(m => m.Send(It.IsAny<IRequest<Result>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Result>, CancellationToken>((request, _) => capturedCommand = request as RemoveForecastSnapshotCommand)
            .ReturnsAsync(Result.Ok());

        var controller = CreateController(mediator.Object);

        // missing version
        var noVersion = await controller.RemoveSnapshot(budget.Id, snapshot.Id, null, CancellationToken.None);
        noVersion.Should().BeOfType<BadRequestObjectResult>();

        // Act
        var actionResult = await controller.RemoveSnapshot(budget.Id, snapshot.Id, "snapshot-v42", CancellationToken.None);

        // Assert
        actionResult.Should().BeOfType<NoContentResult>();
        capturedCommand.Should().NotBeNull();
        capturedCommand!.Snapshot.Should().BeOfType<TrackedForecastSnapshot>();
        capturedCommand.Snapshot.Id.Should().Be(snapshot.Id);
        capturedCommand.Snapshot.Name.Should().Be(snapshot.Name);
        capturedCommand.Snapshot.Cells.Should().HaveCount(snapshot.Cells.Count);
        ((TrackedForecastSnapshot)capturedCommand.Snapshot).Version.Should().Be("snapshot-v42");
    }

    [Fact]
    public async Task CompareSnapshotWithCurrentAndMapRows()
    {
        var mediator = new Mock<IMediator>();
        var budget = CreateBudget();
        mediator.Setup(m => m.Send(It.IsAny<ListOwnedBudgetsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([budget]);

        var snapshot = CreateTrackedSnapshot(budget.Id);
        mediator.Setup(m => m.Send(It.IsAny<GetForecastSnapshotQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<ForecastSnapshot>(snapshot));

        var comparison = new ForecastComparison(
        [
            new ComparisonCell(
                "Rent",
                JanuaryFirst,
                FebruaryFirst,
                new Money(-100m, CurrencyIsoCode.RUB),
                new Money(-100m, CurrencyIsoCode.RUB),
                new Money(-100m, CurrencyIsoCode.RUB),
                new Money(-120m, CurrencyIsoCode.RUB),
                new Money(-20m, CurrencyIsoCode.RUB),
                true,
                false)
        ]);
        mediator.Setup(m => m.Send(It.IsAny<CompareForecastSnapshotQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(comparison));

        var controller = CreateController(mediator.Object);

        // Act
        var actionResult = await controller.CompareSnapshotWithCurrent(budget.Id, snapshot.Id, CancellationToken.None);

        // Assert
        var ok = actionResult.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<ForecastComparisonResponse>().Subject;
        response.SnapshotId.Should().Be(snapshot.Id);
        response.SnapshotName.Should().Be(snapshot.Name);
        var row = response.Rows.Should().ContainSingle().Which;
        row.Description.Should().Be("Rent");
        var cell = row.Cells.Should().ContainSingle().Subject;
        cell.PreviousActual.Should().BeEquivalentTo(new MoneyResponse(-100m, "RUB"));
        cell.CurrentActual.Should().BeEquivalentTo(new MoneyResponse(-120m, "RUB"));
        cell.ActualDrift.Should().BeEquivalentTo(new MoneyResponse(-20m, "RUB"));
        cell.Range.From.Should().Be(JanuaryFirst);
    }

    private ForecastController CreateController(IMediator mediator)
    {
        var controller = new ForecastController(mediator, new RangeBuilder(), new ForecastMapper(new MoneyMapper()))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        return controller;
    }

    private TrackedBudget CreateBudget()
    {
        var criteria = new LogbookCriteria(
            "Spending",
            [
                new LogbookCriteria("Rent", null, null, null, null, Predicate("o => o.Description == \"Rent\""), null, note: "Monthly rent"),
                new LogbookCriteria("Food", null, null, null, null, Predicate("o => o.Description == \"Food\""), null)
            ],
            null,
            null,
            null,
            null,
            null);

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

    private CriteriaBasedLogbook CreateLogbook()
    {
        var budget = CreateBudget();
        var logbook = new CriteriaBasedLogbook(budget.LogbookCriteria.Single().GetCriterion());
        logbook.Register(Operation(budget, "Rent", -100m, new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc)));
        logbook.Register(Operation(budget, "Rent", -90m, new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc)));
        logbook.Register(Operation(budget, "Food", -50m, new DateTime(2026, 2, 10, 0, 0, 0, DateTimeKind.Utc)));
        return logbook;
    }

    private static TrackedOperation Operation(TrackedBudget budget, string description, decimal amount, DateTime timestamp)
    {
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

    private static TrackedForecastSnapshot CreateTrackedSnapshot(Guid budgetId)
    {
        return new TrackedForecastSnapshot(
            Guid.NewGuid(),
            budgetId,
            "January snapshot",
            new DateTime(2026, 3, 1, 6, 0, 0, DateTimeKind.Utc),
            "Spending",
            null,
            JanuaryFirst,
            MarchFirst,
            [
                new SnapshotCell("Rent", JanuaryFirst, FebruaryFirst, new Money(-100m, CurrencyIsoCode.RUB), new Money(-100m, CurrencyIsoCode.RUB), new Money(0m, CurrencyIsoCode.RUB), true),
                new SnapshotCell("Rent", FebruaryFirst, MarchFirst, new Money(-80m, CurrencyIsoCode.RUB), new Money(-90m, CurrencyIsoCode.RUB), new Money(-10m, CurrencyIsoCode.RUB), false)
            ])
        {
            Version = "snapshot-v3"
        };
    }

    private ReadableExpression<Func<Operation, bool>> Predicate(string expression) =>
        _parser.ParseUnaryPredicate<Operation>(expression).Value;
}
