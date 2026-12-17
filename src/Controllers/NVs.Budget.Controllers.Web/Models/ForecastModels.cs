using FluentResults;

namespace NVs.Budget.Controllers.Web.Models;

// Forecast models matching the forecasting API contract
// (api/v0.1/budget/{budgetId}/forecast). Money, error and range shapes are
// shared with the rest of the API and reused from the sibling model files.

/// <summary>
/// One typed-in expected value for a concrete date range.
/// </summary>
public record ExpectedSpanModel(
    DateTime From,
    DateTime Till,
    MoneyResponse Amount,
    decimal Tolerance = 0);

/// <summary>
/// Targets a logbook row (matched by description) and holds per-span expected values.
/// </summary>
public record ExpectationModel(
    string TargetCriterion,
    string? Note,
    IReadOnlyCollection<ExpectedSpanModel> Spans);

public record ExpectationsResponse(
    Guid BudgetId,
    string Version,
    IReadOnlyCollection<ExpectationModel> Expectations);

/// <summary>
/// Replace-all expectations update; <see cref="Version"/> is the budget version for optimistic concurrency.
/// </summary>
public record UpdateExpectationsRequest(
    Guid BudgetId,
    string Version,
    IReadOnlyCollection<ExpectationModel>? Expectations);

public record SaveSnapshotRequest(
    string Name,
    DateTime From,
    DateTime Till,
    string? CronExpression = null,
    string? LogbookCriteria = null,
    string? OutputCurrency = null);

/// <summary>
/// Expected vs actual values of a single criteria row for a single range;
/// <see cref="Expected"/>, <see cref="Deviation"/> and <see cref="IsMatched"/> are null
/// when no expectation span covers the corresponding range.
/// </summary>
public record ForecastCellResponse(
    MoneyResponse? Actual,
    MoneyResponse? Expected,
    MoneyResponse? Deviation,
    bool? IsMatched);

/// <summary>
/// Criteria tree row of a forecast or a snapshot; <see cref="Cells"/>[i] corresponds to <see cref="ForecastResponse.Ranges"/>[i].
/// <see cref="Sum"/> (and structural cells' <see cref="ForecastCellResponse.Actual"/>) is null when the aggregate
/// would mix currencies - foreign-currency legs are never silently dropped.
/// </summary>
public record ForecastRowResponse(
    string Description,
    MoneyResponse? Sum,
    IReadOnlyCollection<ForecastRowResponse> Children,
    IReadOnlyCollection<ForecastCellResponse> Cells,
    string? Note = null);

public record ForecastResponse(
    IReadOnlyCollection<NamedRangeResponse> Ranges,
    IReadOnlyCollection<ForecastRowResponse> Rows,
    IReadOnlyCollection<IReason> Warnings);

public record SnapshotListItemResponse(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    DateTime From,
    DateTime Till,
    string Version);

/// <summary>
/// Stored forecast snapshot with the rows rebuilt as a criteria tree;
/// <see cref="Version"/> must be sent back on removal for optimistic concurrency.
/// </summary>
public record SnapshotResponse(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    string LogbookCriteria,
    string OutputCurrency,
    string Version,
    IReadOnlyCollection<NamedRangeResponse> Ranges,
    IReadOnlyCollection<ForecastRowResponse> Rows,
    IReadOnlyCollection<IReason> Warnings);

public record ComparisonCellResponse(
    NamedRangeResponse Range,
    MoneyResponse? PreviousExpected,
    MoneyResponse? PreviousActual,
    MoneyResponse? CurrentExpected,
    MoneyResponse? CurrentActual,
    MoneyResponse? ActualDrift,
    bool? WasMatched,
    bool? IsMatched);

public record ComparisonRowResponse(
    string Description,
    IReadOnlyCollection<ComparisonCellResponse> Cells);

/// <summary>
/// Snapshot vs freshly recomputed forecast; the current values are carried per cell
/// (<see cref="ComparisonCellResponse.CurrentExpected"/>/<see cref="ComparisonCellResponse.CurrentActual"/>),
/// so no redundant top-level forecast is included.
/// </summary>
public record ForecastComparisonResponse(
    Guid SnapshotId,
    string SnapshotName,
    DateTime SnapshotCreatedAt,
    IReadOnlyCollection<ComparisonRowResponse> Rows,
    IReadOnlyCollection<IReason> Warnings);
