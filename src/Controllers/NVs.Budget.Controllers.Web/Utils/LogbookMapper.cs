using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Controllers.Web.Models;
using NVs.Budget.Utilities.Utc;
using NVs.Budget.Domain.Aggregates;

namespace NVs.Budget.Controllers.Web.Utils;

public class LogbookMapper(OperationMapper operationMapper)
{
    public LogbookEntryResponse ToResponse(CriteriaBasedLogbook logbook, LogbookCriteria? criteria = null)
    {
        var sum = logbook.Sum;
        var currency = sum.GetCurrency();
        var children = logbook.Children
            .Select(kvp => ToResponse(kvp.Value, FindSubcriterion(criteria, kvp.Key.Description)))
            .ToList();

        // Only include operations if there are no children (leaf node)
        var operations = children.Count == 0
            ? logbook.Operations
                .Cast<TrackedOperation>()
                .Select(operationMapper.ToResponse)
                .ToList()
            : new List<OperationResponse>();

        return new LogbookEntryResponse(
            logbook.Criterion.Description,
            new MoneyResponse(sum.Amount, currency.IsoCode.ToString()),
            logbook.From.AsUtcFromApi(),
            logbook.Till.AsUtcFromApi(),
            logbook.Operations.Count(),
            operations,
            children,
            NullIfWhiteSpace(criteria?.Note)
        );
    }

    /// <summary>
    /// Finds the configured counterpart of a logbook node, so that its note can be surfaced to the client.
    /// Nodes generated at runtime (e.g. by substitution-based criteria) have no counterpart and get no note.
    /// Substitution-based criteria ignore their configured subcriteria (see <see cref="LogbookCriteria.GetCriterion"/>),
    /// so their children are never matched against them - otherwise a runtime group whose substituted
    /// value coincides with a subcriterion name would wrongly inherit that subcriterion's note.
    /// </summary>
    private static LogbookCriteria? FindSubcriterion(LogbookCriteria? criteria, string description) =>
        criteria?.Substitution is null
            ? criteria?.Subcriteria?.FirstOrDefault(s => string.Equals(s.Description, description, StringComparison.Ordinal))
            : null;

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
