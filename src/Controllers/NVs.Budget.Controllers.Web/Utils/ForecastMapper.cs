using FluentResults;
using NMoneys;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Controllers.Web.Models;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Utilities.Utc;

namespace NVs.Budget.Controllers.Web.Utils;

/// <summary>
/// Maps forecasting domain entities to/from the REST API models:
/// expectations (request parsing and response building), forecasts (logbook tree with attached cells),
/// stored snapshots (tree rebuilt from the budget logbook criteria) and snapshot comparisons.
/// </summary>
public class ForecastMapper(MoneyMapper moneyMapper)
{
    public ExpectationsResponse ToResponse(TrackedBudget budget) => new(
        budget.Id,
        budget.Version ?? string.Empty,
        budget.Expectations.Select(e => ToResponse(e)).ToList());

    public ExpectationModel ToResponse(Expectation expectation) => new(
        expectation.TargetCriterion,
        NullIfWhiteSpace(expectation.Note),
        expectation.Spans.Select(s => ToResponse(s)).ToList());

    public ExpectedSpanModel ToResponse(ExpectedSpan span) => new(
        span.From.AsUtcFromApi(),
        span.Till.AsUtcFromApi(),
        ToMoneyResponse(span.Amount),
        span.Tolerance);

    public Result<Expectation> FromRequest(ExpectationModel request)
    {
        if (string.IsNullOrWhiteSpace(request.TargetCriterion))
        {
            return Result.Fail<Expectation>("Target criterion of an expectation is not set!");
        }

        var spans = new List<ExpectedSpan>();
        foreach (var spanRequest in request.Spans ?? [])
        {
            if (spanRequest is null)
            {
                continue;
            }

            var moneyResult = moneyMapper.ParseMoney(spanRequest.Amount);
            if (moneyResult.IsFailed)
            {
                return Result.Fail<Expectation>(moneyResult.Errors);
            }

            try
            {
                spans.Add(new ExpectedSpan(
                    spanRequest.From.AsUtcFromApi(),
                    spanRequest.Till.AsUtcFromApi(),
                    moneyResult.Value,
                    spanRequest.Tolerance));
            }
            catch (ArgumentException e)
            {
                return Result.Fail<Expectation>(e.Message);
            }
        }

        return Expectation.Create(request.TargetCriterion, spans, NullIfWhiteSpace(request.Note));
    }

    public NamedRangeResponse ToResponse(NamedRange range) => new(
        range.Name,
        range.From.AsUtcFromApi(),
        range.Till.AsUtcFromApi());

    /// <summary>
    /// Builds a forecast response: the whole logbook tree with per-node sums, actual-only cells for every range
    /// and expected/deviation/matched values attached to the nodes targeted by expectations
    /// (matched by description, case-insensitively - the same way the domain matches them).
    /// </summary>
    public ForecastResponse ToResponse(
        CriteriaBasedLogbook logbook,
        Forecast forecast,
        IReadOnlyList<NamedRange> ranges,
        LogbookCriteria? criteria = null,
        IReadOnlyCollection<IReason>? warnings = null)
    {
        var rows = new[] { ToRowResponse(logbook, forecast, ranges, criteria) };
        return new ForecastResponse(
            ranges.Select(r => ToResponse(r)).ToList(),
            rows,
            (warnings ?? []).ToList());
    }

    public SnapshotListItemResponse ToListItemResponse(ForecastSnapshot snapshot) => new(
        snapshot.Id,
        snapshot.Name,
        snapshot.CreatedAt.AsUtcFromApi(),
        snapshot.From.AsUtcFromApi(),
        snapshot.Till.AsUtcFromApi(),
        (snapshot as TrackedForecastSnapshot)?.Version ?? string.Empty);

    /// <summary>
    /// Rebuilds the snapshot rows as a tree following the budget's logbook criteria (selected by the stored
    /// criteria name, falling back to the first one). Nodes without stored cells are kept only when they wrap
    /// kept descendants; stored targets missing from the current criteria set become detached root-level rows
    /// plus a warning entry, so that history is never lost.
    /// </summary>
    public SnapshotResponse ToResponse(ForecastSnapshot snapshot, TrackedBudget budget)
    {
        var criteria = budget.LogbookCriteria.FirstOrDefault(c =>
                c.Description.Equals(snapshot.LogbookCriteriaName, StringComparison.OrdinalIgnoreCase))
            ?? budget.LogbookCriteria.FirstOrDefault();

        var rangeBounds = snapshot.Cells
            .Select(c => (c.From, c.Till))
            .Distinct()
            .OrderBy(r => r.From)
            .ThenBy(r => r.Till)
            .ToList();

        var ranges = rangeBounds
            .Select(r => new NamedRangeResponse(NameStoredRange(r.From, r.Till), r.From.AsUtcFromApi(), r.Till.AsUtcFromApi()))
            .ToList();

        var currency = snapshot.OutputCurrency
            ?? snapshot.Cells.FirstOrDefault()?.Actual.GetCurrency()
            ?? Currency.Xxx;

        var storedCells = snapshot.Cells
            .GroupBy(c => c.TargetCriterion, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.From).ThenBy(c => c.Till).ToList(), StringComparer.OrdinalIgnoreCase);

        var matchedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<IReason>();
        var rows = new List<ForecastRowResponse>();

        if (criteria is not null)
        {
            var root = BuildSnapshotRow(criteria, storedCells, rangeBounds, currency, matchedTargets);
            if (root is not null)
            {
                rows.Add(root);
            }
        }

        foreach (var target in storedCells.Keys.Where(t => !matchedTargets.Contains(t)))
        {
            rows.Add(BuildDetachedRow(storedCells[target], rangeBounds, currency));
            warnings.Add(new Error(
                $"Logbook criterion '{target}' targeted by the snapshot is not found among the budget logbook criteria; its stored values are shown as a detached row"));
        }

        return new SnapshotResponse(
            snapshot.Id,
            snapshot.Name,
            snapshot.CreatedAt.AsUtcFromApi(),
            snapshot.LogbookCriteriaName,
            currency.IsoCode.ToString(),
            (snapshot as TrackedForecastSnapshot)?.Version ?? string.Empty,
            ranges,
            rows,
            warnings);
    }

    public ForecastComparisonResponse ToResponse(ForecastSnapshot snapshot, ForecastComparison comparison, IEnumerable<IReason>? warnings = null)
    {
        var rows = comparison.Cells
            .GroupBy(c => c.TargetCriterion, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ComparisonRowResponse(
                group.Key,
                group
                    .OrderBy(c => c.From).ThenBy(c => c.Till)
                    .Select(c => new ComparisonCellResponse(
                        new NamedRangeResponse(NameStoredRange(c.From, c.Till), c.From.AsUtcFromApi(), c.Till.AsUtcFromApi()),
                        ToNullableMoneyResponse(c.PreviousExpected),
                        ToNullableMoneyResponse(c.PreviousActual),
                        ToNullableMoneyResponse(c.CurrentExpected),
                        ToNullableMoneyResponse(c.CurrentActual),
                        ToNullableMoneyResponse(c.ActualDrift),
                        c.WasMatched,
                        c.IsMatched))
                    .ToList()))
            .ToList();

        return new ForecastComparisonResponse(
            snapshot.Id,
            snapshot.Name,
            snapshot.CreatedAt.AsUtcFromApi(),
            rows,
            (warnings ?? []).ToList());
    }

    private ForecastRowResponse ToRowResponse(
        CriteriaBasedLogbook node,
        Forecast forecast,
        IReadOnlyList<NamedRange> ranges,
        LogbookCriteria? criteria)
    {
        var children = node.Children
            .Select(kvp => ToRowResponse(kvp.Value, forecast, ranges, FindSubcriterion(criteria, kvp.Key.Description)))
            .ToList();

        var entry = forecast.Entries.FirstOrDefault(e =>
            string.Equals(e.TargetCriterion, node.Criterion.Description, StringComparison.OrdinalIgnoreCase));

        var currency = node.IsEmpty ? Currency.Xxx : node.Sum.GetCurrency();

        var cells = new List<ForecastCellResponse>(ranges.Count);
        for (var i = 0; i < ranges.Count; i++)
        {
            var subrange = node[ranges[i].From, ranges[i].Till];
            var entryCell = entry?.Cells.ElementAtOrDefault(i);
            cells.Add(new ForecastCellResponse(
                ToMoneyResponse(subrange.IsEmpty ? Money.Zero(currency) : subrange.Sum),
                ToNullableMoneyResponse(entryCell?.Expected),
                ToNullableMoneyResponse(entryCell?.Deviation),
                entryCell?.IsMatched));
        }

        return new ForecastRowResponse(
            node.Criterion.Description,
            ToMoneyResponse(node.IsEmpty ? Money.Zero(currency) : node.Sum),
            children,
            cells,
            NullIfWhiteSpace(criteria?.Note));
    }

    private ForecastRowResponse? BuildSnapshotRow(
        LogbookCriteria criteria,
        IReadOnlyDictionary<string, List<SnapshotCell>> storedCells,
        IReadOnlyList<(DateTime From, DateTime Till)> ranges,
        Currency currency,
        ISet<string> matchedTargets)
    {
        var children = (criteria.Subcriteria ?? [])
            .Select(sub => BuildSnapshotRow(sub, storedCells, ranges, currency, matchedTargets))
            .Where(row => row is not null)
            .Select(row => row!)
            .ToList();

        storedCells.TryGetValue(criteria.Description, out var cells);
        var hasCells = cells is { Count: > 0 };
        if (!hasCells && children.Count == 0)
        {
            return null;
        }

        // Zero-fills for ranges without a stored cell use the row's own currency (its first stored
        // cell) so they never turn a single-currency row into a mixed-currency aggregate.
        var rowCurrency = hasCells ? cells![0].Actual.GetCurrency() : currency;

        List<ForecastCellResponse> cellResponses;
        if (hasCells)
        {
            matchedTargets.Add(criteria.Description);
            cellResponses = ranges
                .Select(r => cells!.FirstOrDefault(c => c.From == r.From && c.Till == r.Till))
                .Select(c => c is null
                    ? new ForecastCellResponse(ToMoneyResponse(Money.Zero(rowCurrency)), null, null, null)
                    : new ForecastCellResponse(
                        ToMoneyResponse(c.Actual),
                        ToNullableMoneyResponse(c.Expected),
                        ToNullableMoneyResponse(c.Deviation),
                        c.IsMatched))
                .ToList();
        }
        else
        {
            // A node kept only to preserve the tree structure carries the aggregate of its kept children
            cellResponses = ranges
                .Select((r, i) => new ForecastCellResponse(
                    SumMoneyResponses(children.Select(child => child.Cells.ElementAt(i).Actual), currency),
                    null,
                    null,
                    null))
                .ToList();
        }

        return new ForecastRowResponse(
            criteria.Description,
            SumMoneyResponses(cellResponses.Select(c => c.Actual), rowCurrency),
            children,
            cellResponses,
            NullIfWhiteSpace(criteria.Note));
    }

    private static ForecastRowResponse BuildDetachedRow(
        IReadOnlyList<SnapshotCell> cells,
        IReadOnlyList<(DateTime From, DateTime Till)> ranges,
        Currency currency)
    {
        var rowCurrency = cells[0].Actual.GetCurrency();
        var cellResponses = ranges
            .Select(r => cells.FirstOrDefault(c => c.From == r.From && c.Till == r.Till))
            .Select(c => c is null
                ? new ForecastCellResponse(ToMoneyResponse(Money.Zero(rowCurrency)), null, null, null)
                : new ForecastCellResponse(
                    ToMoneyResponse(c.Actual),
                    ToNullableMoneyResponse(c.Expected),
                    ToNullableMoneyResponse(c.Deviation),
                    c.IsMatched))
            .ToList();

        return new ForecastRowResponse(
            cells.First().TargetCriterion,
            SumMoneyResponses(cellResponses.Select(c => c.Actual), currency),
            [],
            cellResponses,
            null);
    }

    /// <summary>
    /// Finds the configured counterpart of a logbook node, so that its note can be surfaced to the client
    /// (mirrors <see cref="LogbookMapper"/>).
    /// </summary>
    private static LogbookCriteria? FindSubcriterion(LogbookCriteria? criteria, string description) =>
        criteria?.Substitution is null
            ? criteria?.Subcriteria?.FirstOrDefault(s => string.Equals(s.Description, description, StringComparison.Ordinal))
            : null;

    /// <summary>
    /// Snapshots store plain date bounds only, so their ranges are named the way <see cref="RangeBuilder"/>
    /// names a cron-less window.
    /// </summary>
    private static string NameStoredRange(DateTime from, DateTime till) => $"{from:dd/MM} - {till:dd/MM}";

    private static MoneyResponse ToMoneyResponse(Money money) => new(money.Amount, money.GetCurrency().IsoCode.ToString());

    private static MoneyResponse? ToNullableMoneyResponse(Money? money) => money is null ? null : ToMoneyResponse(money.Value);

    /// <summary>
    /// Sums same-currency amounts; returns null when the input mixes currencies instead of
    /// silently dropping the foreign-currency legs.
    /// </summary>
    private static MoneyResponse? SumMoneyResponses(IEnumerable<MoneyResponse?> amounts, Currency fallbackCurrency)
    {
        var list = amounts.ToList();
        if (list.Count == 0)
        {
            return ToMoneyResponse(Money.Zero(fallbackCurrency));
        }

        if (list.Any(a => a is null))
        {
            return null;
        }

        var currency = list[0]!.CurrencyCode;
        if (list.Any(a => a!.CurrencyCode != currency))
        {
            return null;
        }

        return new MoneyResponse(list.Sum(a => a!.Value), currency);
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
