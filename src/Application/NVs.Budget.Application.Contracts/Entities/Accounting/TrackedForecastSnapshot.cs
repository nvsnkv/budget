using NMoneys;
using NVs.Budget.Domain.Entities.Forecasting;

namespace NVs.Budget.Application.Contracts.Entities.Accounting;

/// <summary>
/// A <see cref="ForecastSnapshot"/> loaded from (or saved to) the storage: carries the
/// <see cref="Version"/> of the stored record for optimistic concurrency, mirroring other tracked entities.
/// All snapshots returned by the application services are tracked; snapshots scheduled for removal
/// must carry the version observed at load time.
/// </summary>
public class TrackedForecastSnapshot(
    Guid id,
    Guid budgetId,
    string name,
    DateTime createdAt,
    string logbookCriteriaName,
    Currency? outputCurrency,
    DateTime from,
    DateTime till,
    IEnumerable<SnapshotCell> cells)
    : ForecastSnapshot(id, budgetId, name, createdAt, logbookCriteriaName, outputCurrency, from, till, cells), ITrackableEntity<Guid>
{
    public string? Version { get; set; }
}
