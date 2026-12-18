using FluentAssertions;
using NMoneys;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Errors;

namespace NVs.Budget.Domain.Tests;

public class ExpectationShould
{
    private static readonly DateTime Jan1 = new(2024, 1, 1);
    private static readonly DateTime Feb1 = new(2024, 2, 1);
    private static readonly DateTime Mar1 = new(2024, 3, 1);
    private static readonly DateTime Apr1 = new(2024, 4, 1);

    [Fact]
    public void BeEmptyByDefault()
    {
        var expectation = new Expectation("Rent", Enumerable.Empty<ExpectedSpan>());

        expectation.IsEmpty.Should().BeTrue();
        expectation.From.Should().Be(DateTime.MinValue);
        expectation.Till.Should().Be(DateTime.MaxValue);
        expectation.Sum.Should().Be(Money.Zero());
        expectation.Spans.Should().BeEmpty();
    }

    [Fact]
    public void ComputeBoundsAndSumOfItsSpans()
    {
        var late = new ExpectedSpan(Feb1, Mar1, new Money(-100m, CurrencyIsoCode.EUR));
        var early = new ExpectedSpan(Jan1, Feb1, new Money(-200m, CurrencyIsoCode.EUR));
        var expectation = new Expectation("Rent", new[] { late, early });

        expectation.IsEmpty.Should().BeFalse();
        expectation.From.Should().Be(Jan1);
        expectation.Till.Should().Be(Mar1);
        expectation.Sum.Should().Be(new Money(-300m, CurrencyIsoCode.EUR));
        expectation.Spans.Should().BeEquivalentTo(new[] { early, late });
    }

    [Fact]
    public void SelectOverlappingSpansViaIndexer()
    {
        var january = new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR));
        var february = new ExpectedSpan(Feb1, Mar1, new Money(-200m, CurrencyIsoCode.EUR));
        var expectation = new Expectation("Rent", new[] { january, february });

        var subExpectation = expectation[Feb1, Mar1];

        subExpectation.TargetCriterion.Should().Be("Rent");
        subExpectation.Spans.Should().BeEquivalentTo(new[] { february });
        subExpectation.Sum.Should().Be(new Money(-200m, CurrencyIsoCode.EUR));
    }

    [Fact]
    public void KeepSpansCrossingRangeBoundsWhole()
    {
        var late = new ExpectedSpan(new DateTime(2024, 2, 15), Apr1, new Money(-300m, CurrencyIsoCode.EUR));
        var expectation = new Expectation("Rent", new[] { late });

        var subExpectation = expectation[Feb1, Mar1];

        subExpectation.Spans.Should().BeEquivalentTo(new[] { late });
        subExpectation.From.Should().Be(new DateTime(2024, 2, 15));
        subExpectation.Till.Should().Be(Apr1);
        subExpectation.Sum.Should().Be(new Money(-300m, CurrencyIsoCode.EUR));
    }

    [Fact]
    public void AcceptTouchingSpans()
    {
        var january = new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR));
        var february = new ExpectedSpan(Feb1, Mar1, new Money(-200m, CurrencyIsoCode.EUR));

        var expectation = new Expectation("Rent", new[] { january, february });

        expectation.IsEmpty.Should().BeFalse();
        expectation.Sum.Should().Be(new Money(-300m, CurrencyIsoCode.EUR));
    }

    [Fact]
    public void RejectOverlappingSpans()
    {
        var first = new ExpectedSpan(Jan1, new DateTime(2024, 1, 16), new Money(-100m, CurrencyIsoCode.EUR));
        var second = new ExpectedSpan(new DateTime(2024, 1, 15), Feb1, new Money(-200m, CurrencyIsoCode.EUR));

        var act = () => new Expectation("Rent", new[] { first, second });

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RejectSpansInDifferentCurrencies()
    {
        var first = new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR));
        var second = new ExpectedSpan(Feb1, Mar1, new Money(-200m, CurrencyIsoCode.USD));

        var act = () => new Expectation("Rent", new[] { first, second });

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RejectEmptyTargetCriterion()
    {
        var act = () => new Expectation(string.Empty, Enumerable.Empty<ExpectedSpan>());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RejectInvertedSpans()
    {
        var act = () => new ExpectedSpan(Feb1, Jan1, new Money(-100m, CurrencyIsoCode.EUR));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RejectNegativeTolerance()
    {
        var act = () => new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR), -1m);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CreateValidExpectationsViaFactory()
    {
        var result = Expectation.Create("Rent", new[] { new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR)) });

        result.IsSuccess.Should().BeTrue();
        result.Value.Sum.Should().Be(new Money(-100m, CurrencyIsoCode.EUR));
    }

    [Fact]
    public void ReturnFailureFromFactoryForInvalidInput()
    {
        var first = new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR));
        var second = new ExpectedSpan(Jan1, Mar1, new Money(-200m, CurrencyIsoCode.EUR));

        var result = Expectation.Create("Rent", new[] { first, second });

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<InvalidExpectationError>();
    }

    [Fact]
    public void AcceptAnOptionalNote()
    {
        var expectation = new Expectation("Rent", new[] { new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR)) }, "monthly rent");

        expectation.Note.Should().Be("monthly rent");
        new Expectation("Rent", Enumerable.Empty<ExpectedSpan>()).Note.Should().BeNull();

        Expectation.Create("Rent", new[] { new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR)) }, "via factory").Value.Note.Should().Be("via factory");
    }

    [Fact]
    public void KeepNoteOnSubExpectations()
    {
        var expectation = new Expectation("Rent", new[]
        {
            new ExpectedSpan(Jan1, Feb1, new Money(-100m, CurrencyIsoCode.EUR)),
            new ExpectedSpan(Feb1, Mar1, new Money(-200m, CurrencyIsoCode.EUR))
        }, "monthly rent");

        var subExpectation = expectation[Feb1, Mar1];

        subExpectation.Note.Should().Be("monthly rent");
        subExpectation.Sum.Should().Be(new Money(-200m, CurrencyIsoCode.EUR));
    }
}
