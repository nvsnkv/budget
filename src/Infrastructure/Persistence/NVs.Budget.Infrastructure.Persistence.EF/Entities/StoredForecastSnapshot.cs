using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using NVs.Budget.Application.Contracts.Entities;

namespace NVs.Budget.Infrastructure.Persistence.EF.Entities;

[DebuggerDisplay("{GetType().Name} {Id}")]
[SuppressMessage("ReSharper", "ClassWithVirtualMembersNeverInherited.Global", Justification = "Virtual nav props are required to perform lazy load")]
internal class StoredForecastSnapshot(Guid id, Guid budgetId, string name) : DbRecord, ITrackableEntity<Guid>
{
    public static readonly StoredForecastSnapshot Invalid = new(Guid.Empty, Guid.Empty, string.Empty);

    [Key]
    public Guid Id { get; [UsedImplicitly] private set; } = id;
    public Guid BudgetId { get; set; } = budgetId;
    public string Name { get; set; } = name;
    public string LogbookCriteriaName { get; set; } = string.Empty;
    public string? OutputCurrency { get; set; }
    public DateTime From { get; set; }
    public DateTime Till { get; set; }
    public string? Version { get; set; } = string.Empty;
    public IList<StoredSnapshotCell> Cells { get; set; } = new List<StoredSnapshotCell>();

    public virtual StoredBudget Budget { get; set; } = StoredBudget.Invalid;
}

internal class StoredSnapshotCell
{
    public string TargetCriterion { get; set; } = string.Empty;
    public DateTime From { get; set; }
    public DateTime Till { get; set; }
    public decimal? ExpectedAmount { get; set; }
    public string? ExpectedCurrencyCode { get; set; }
    public decimal ActualAmount { get; set; }
    public string ActualCurrencyCode { get; set; } = string.Empty;
    public decimal? DeviationAmount { get; set; }
    public string? DeviationCurrencyCode { get; set; }
    public bool? IsMatched { get; set; }
}
