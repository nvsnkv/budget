using FluentAssertions;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Domain.Entities.Operations;
using NVs.Budget.Domain.ValueObjects;
using NVs.Budget.Controllers.Web.Utils;
using NVs.Budget.Utilities.Expressions;

namespace NVs.Budget.Controllers.Web.Tests;

public class LogbookMapperShould
{
    private readonly LogbookMapper _mapper;
    private readonly ReadableExpressionsParser _parser;

    public LogbookMapperShould()
    {
        _parser = ReadableExpressionsParser.Default.RegisterAdditionalTypes(
            typeof(TrackedOperation),
            typeof(Operation)
        );
        _mapper = new LogbookMapper(new OperationMapper(new MoneyMapper()));
    }

    [Fact]
    public void CarryNotesOfConfiguredCriteriaIntoResponse()
    {
        // Arrange
        var criteria = new LogbookCriteria(
            "Root",
            [
                new LogbookCriteria("With note", null, null, null, null, Criteria("o => true"), null, note: "First subcriterion note"),
                new LogbookCriteria("Without note", null, null, null, null, Criteria("o => false"), null)
            ],
            null,
            null,
            null,
            null,
            null,
            note: "Root note");

        var logbook = new CriteriaBasedLogbook(criteria.GetCriterion());

        // Act
        var response = _mapper.ToResponse(logbook, criteria);

        // Assert
        response.Description.Should().Be("Root");
        response.Note.Should().Be("Root note");
        response.Children.Should().HaveCount(2);
        response.Children.Single(c => c.Description == "With note").Note.Should().Be("First subcriterion note");
        response.Children.Single(c => c.Description == "Without note").Note.Should().BeNull();
    }

    [Fact]
    public void LeaveNoteEmptyForDynamicallyGeneratedGroups()
    {
        // Arrange
        var substitution = _parser.ParseUnaryConversion<Operation>("o => o.Description").Value;
        var criteria = new LogbookCriteria(
            "By description",
            null,
            null,
            null,
            substitution,
            null,
            null,
            note: "Groups operations by their description");

        var logbook = new CriteriaBasedLogbook(criteria.GetCriterion());

        // Act
        var response = _mapper.ToResponse(logbook, criteria);

        // Assert
        response.Note.Should().Be("Groups operations by their description");
        // Children of substitution-based criteria are generated at runtime and have no configured counterpart
        response.Children.Should().OnlyContain(c => c.Note == null);
    }

    [Fact]
    public void NotAttachNotesOfSubcriteriaIgnoredBySubstitutionCriteria()
    {
        // Arrange
        var substitution = _parser.ParseUnaryConversion<Operation>("o => o.Description").Value;
        var criteria = new LogbookCriteria(
            "By description",
            // GetCriterion() ignores subcriteria when substitution is set, so these are never used -
            // a runtime group named "Rent" must not inherit the "Rent" subcriterion's note
            [new LogbookCriteria("Rent", null, null, null, null, Criteria("o => false"), null, note: "Monthly rent payment")],
            null,
            null,
            substitution,
            null,
            null,
            note: "Groups operations by their description");

        var logbook = new CriteriaBasedLogbook(criteria.GetCriterion());
        var budget = new NVs.Budget.Domain.Entities.Budgets.Budget(Guid.NewGuid(), "Test budget", [new Owner(Guid.NewGuid(), "Tester")]);
        var operation = new TrackedOperation(
            Guid.NewGuid(),
            DateTime.UtcNow,
            new NMoneys.Money(-100m, NMoneys.CurrencyIsoCode.RUB),
            "Rent",
            string.Empty,
            budget,
            Enumerable.Empty<Tag>(),
            null);
        logbook.Register(operation);

        // Act
        var response = _mapper.ToResponse(logbook, criteria);

        // Assert
        response.Note.Should().Be("Groups operations by their description");
        response.Children.Should().Contain(c => c.Description == "Rent")
            .Which.Note.Should().BeNull();
    }

    [Fact]
    public void ProduceNoNotesWhenConfiguredCriteriaAreNotProvided()
    {
        // Arrange
        var criteria = new LogbookCriteria(
            "Root",
            [new LogbookCriteria("Child", null, null, null, null, Criteria("o => true"), null, note: "Child note")],
            null,
            null,
            null,
            null,
            null);

        var logbook = new CriteriaBasedLogbook(criteria.GetCriterion());

        // Act
        var response = _mapper.ToResponse(logbook);

        // Assert
        response.Note.Should().BeNull();
        response.Children.Should().HaveCount(1);
        response.Children.Single().Note.Should().BeNull();
    }

    private ReadableExpression<Func<Operation, bool>> Criteria(string expression) =>
        _parser.ParseUnaryPredicate<Operation>(expression).Value;
}
