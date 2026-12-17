using FluentResults;
using NMoneys;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Errors;
using NVs.Budget.Domain.Extensions;

namespace NVs.Budget.Domain.Aggregates;

public class Forecast
{
    private readonly List<ForecastEntry> _entries;

    private Forecast(IEnumerable<ForecastEntry> entries)
    {
        _entries = entries.ToList();
    }

    public IReadOnlyList<ForecastEntry> Entries => _entries.AsReadOnly();

    public static Result<Forecast> Create(CriteriaBasedLogbook logbook, IReadOnlyCollection<Expectation> expectations, IReadOnlyList<(DateTime From, DateTime Till)> ranges)
    {
        var errors = new List<IError>();
        var warnings = new List<IReason>();

        var entries = new List<ForecastEntry>();
        foreach (var group in expectations.GroupBy(e => e.TargetCriterion, StringComparer.OrdinalIgnoreCase))
        {
            var node = FindNode(logbook, group.Key);
            if (node is null)
            {
                warnings.Add(new CriterionNotFoundWarning(group.Key));
                continue;
            }

            var logbookCurrency = node.IsEmpty ? null : node.Sum.GetCurrency();
            var cells = ranges.Select(range => CreateCell(node, logbookCurrency, group.Key, group, range.From, range.Till, errors));
            entries.Add(new ForecastEntry(group.Key, cells));
        }

        var forecast = new Forecast(entries);
        var result = Result.Ok(forecast);
        foreach (var reason in warnings.Concat(errors))
        {
            result = result.WithReason(reason);
        }

        return result;
    }

    private static CriteriaBasedLogbook? FindNode(CriteriaBasedLogbook logbook, string targetCriterion)
    {
        if (string.Equals(logbook.Criterion.Description, targetCriterion, StringComparison.OrdinalIgnoreCase))
        {
            return logbook;
        }

        return logbook.Children.Values
            .Select(child => FindNode(child, targetCriterion))
            .FirstOrDefault(matched => matched is not null);
    }

    private static ForecastCell CreateCell(CriteriaBasedLogbook node, Currency? logbookCurrency, string targetCriterion, IEnumerable<Expectation> expectations, DateTime from, DateTime till, List<IError> errors)
    {
        var subrange = node[from, till];
        var spans = expectations.SelectMany(e => e[from, till].Spans).ToList();

        if (!spans.Any())
        {
            return new ForecastCell(from, till, null, SumSubrange(subrange, logbookCurrency ?? Currency.Xxx), null, null);
        }

        var currencies = spans.Select(s => s.Amount.GetCurrency()).Distinct().ToList();
        var currency = logbookCurrency ?? currencies.First();

        if (currencies.Count > 1 || currencies.Any(c => c != currency))
        {
            foreach (var mismatched in currencies.Where(c => c != currency))
            {
                errors.Add(new ForecastCurrencyMismatchError(currency, mismatched)
                    .WithMetadata(nameof(Expectation.TargetCriterion), targetCriterion)
                    .WithMetadata(nameof(ForecastCell.From), from)
                    .WithMetadata(nameof(ForecastCell.Till), till)
                );
            }

            return new ForecastCell(from, till, null, SumSubrange(subrange, currency), null, false);
        }

        var actual = SumSubrange(subrange, currency);
        var expected = spans.Select(s => s.Amount).Aggregate((left, right) => left + right);
        var deviation = actual - expected;
        var isMatched = spans.All(s => Matches(node, s));

        return new ForecastCell(from, till, expected, actual, deviation, isMatched);
    }

    private static bool Matches(CriteriaBasedLogbook node, ExpectedSpan span)
    {
        var actual = SumSubrange(node[span.From, span.Till], span.Amount.GetCurrency());
        var deviation = (actual - span.Amount).Abs();
        return deviation.Amount <= span.Tolerance;
    }

    private static Money SumSubrange(Logbook subrange, Currency currency)
    {
        return subrange.IsEmpty ? Money.Zero(currency) : subrange.Sum;
    }
}

public class ForecastEntry
{
    private readonly List<ForecastCell> _cells;

    public ForecastEntry(string targetCriterion, IEnumerable<ForecastCell> cells)
    {
        TargetCriterion = targetCriterion;
        _cells = cells.ToList();
    }

    public string TargetCriterion { get; }

    public IReadOnlyList<ForecastCell> Cells => _cells.AsReadOnly();
}

public class ForecastCell(DateTime from, DateTime till, Money? expected, Money? actual, Money? deviation, bool? isMatched)
{
    public DateTime From { get; } = from;

    public DateTime Till { get; } = till;

    public Money? Expected { get; } = expected;

    public Money? Actual { get; } = actual;

    public Money? Deviation { get; } = deviation;

    public bool? IsMatched { get; } = isMatched;
}
