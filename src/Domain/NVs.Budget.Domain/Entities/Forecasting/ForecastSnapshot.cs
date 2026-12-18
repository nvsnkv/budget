using NMoneys;
using NVs.Budget.Domain.Aggregates;

namespace NVs.Budget.Domain.Entities.Forecasting;

public class ForecastSnapshot : EntityBase<Guid>
{
    private readonly List<SnapshotCell> _cells;

    public ForecastSnapshot(Guid id, Guid budgetId, string name, DateTime createdAt, string logbookCriteriaName, Currency? outputCurrency, DateTime from, DateTime till, IEnumerable<SnapshotCell> cells) : base(id)
    {
        BudgetId = budgetId;
        Name = name;
        CreatedAt = createdAt;
        LogbookCriteriaName = logbookCriteriaName;
        OutputCurrency = outputCurrency;
        From = from;
        Till = till;
        _cells = cells.ToList();
    }

    public Guid BudgetId { get; }

    public string Name { get; }

    public DateTime CreatedAt { get; }

    public string LogbookCriteriaName { get; }

    public Currency? OutputCurrency { get; }

    public DateTime From { get; }

    public DateTime Till { get; }

    public IReadOnlyList<SnapshotCell> Cells => _cells.AsReadOnly();

    public static ForecastSnapshot Capture(Forecast forecast, Guid budgetId, string name, string logbookCriteriaName, Currency? outputCurrency, DateTime from, DateTime till)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new ArgumentException("Snapshot name is not set!", nameof(name));
        }

        var cells = forecast.Entries.SelectMany(e => e.Cells.Select(c => new SnapshotCell(e.TargetCriterion, c.From, c.Till, c.Expected, c.Actual ?? Money.Zero(), c.Deviation, c.IsMatched)));
        return new ForecastSnapshot(Guid.NewGuid(), budgetId, name, DateTime.UtcNow, logbookCriteriaName, outputCurrency, from, till, cells);
    }

    public ForecastComparison CompareTo(Forecast current)
    {
        var previousCells = Cells
            .GroupBy(c => (c.TargetCriterion.ToUpperInvariant(), c.From, c.Till))
            .ToDictionary(g => g.Key, g => g.First());

        var currentCells = current.Entries
            .SelectMany(e => e.Cells.Select(c => (Criterion: e.TargetCriterion, Cell: c)))
            .GroupBy(x => (x.Criterion.ToUpperInvariant(), x.Cell.From, x.Cell.Till))
            .ToDictionary(g => g.Key, g => g.First());

        var keys = previousCells.Keys.Concat(currentCells.Keys.Where(key => !previousCells.ContainsKey(key)));

        var cells = keys.Select(key =>
        {
            previousCells.TryGetValue(key, out var previous);
            currentCells.TryGetValue(key, out var current);

            Money? drift = null;
            var currentActual = current.Cell?.Actual;
            if (previous is not null && currentActual.HasValue && currentActual.Value.GetCurrency() == previous.Actual.GetCurrency())
            {
                drift = currentActual.Value - previous.Actual;
            }

            return new ComparisonCell(
                previous?.TargetCriterion ?? current.Criterion ?? key.Item1,
                key.Item2,
                key.Item3,
                previous?.Expected,
                previous?.Actual,
                current.Cell?.Expected,
                current.Cell?.Actual,
                drift,
                previous?.IsMatched,
                current.Cell?.IsMatched);
        });

        return new ForecastComparison(cells);
    }
}

public class SnapshotCell(string targetCriterion, DateTime from, DateTime till, Money? expected, Money actual, Money? deviation, bool? isMatched)
{
    public string TargetCriterion { get; } = targetCriterion;

    public DateTime From { get; } = from;

    public DateTime Till { get; } = till;

    public Money? Expected { get; } = expected;

    public Money Actual { get; } = actual;

    public Money? Deviation { get; } = deviation;

    public bool? IsMatched { get; } = isMatched;
}

public class ForecastComparison
{
    private readonly List<ComparisonCell> _cells;

    public ForecastComparison(IEnumerable<ComparisonCell> cells)
    {
        _cells = cells.ToList();
    }

    public IReadOnlyList<ComparisonCell> Cells => _cells.AsReadOnly();
}

public class ComparisonCell(string targetCriterion, DateTime from, DateTime till, Money? previousExpected, Money? previousActual, Money? currentExpected, Money? currentActual, Money? actualDrift, bool? wasMatched, bool? isMatched)
{
    public string TargetCriterion { get; } = targetCriterion;

    public DateTime From { get; } = from;

    public DateTime Till { get; } = till;

    public Money? PreviousExpected { get; } = previousExpected;

    public Money? PreviousActual { get; } = previousActual;

    public Money? CurrentExpected { get; } = currentExpected;

    public Money? CurrentActual { get; } = currentActual;

    public Money? ActualDrift { get; } = actualDrift;

    public bool? WasMatched { get; } = wasMatched;

    public bool? IsMatched { get; } = isMatched;
}
