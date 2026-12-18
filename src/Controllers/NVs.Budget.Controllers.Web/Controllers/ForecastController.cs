using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Asp.Versioning;
using FluentResults;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Application.Contracts.UseCases.Budgets;
using NVs.Budget.Application.Contracts.UseCases.Forecasting;
using NVs.Budget.Application.Contracts.UseCases.Operations;
using NVs.Budget.Controllers.Web.Models;
using NVs.Budget.Controllers.Web.Utils;
using NVs.Budget.Domain.Aggregates;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Utilities.Expressions;
using NVs.Budget.Utilities.Utc;

namespace NVs.Budget.Controllers.Web.Controllers;

/// <summary>
/// Forecasting endpoints: expectations (per-span expected values attached to logbook criteria),
/// the computed forecast (expected vs actual per criteria row and range) and stored forecast snapshots.
/// Cron expressions live only here - everything below this layer works with plain dates.
/// </summary>
[Authorize]
[ApiVersion("0.1")]
[Route("api/v{version:apiVersion}/budget/{budgetId:guid}/[controller]")]
[Produces("application/json", "application/yaml", "text/yaml")]
public class ForecastController(
    IMediator mediator,
    RangeBuilder rangeBuilder,
    ForecastMapper mapper) : Controller
{
    /// <summary>
    /// Gets cron-expanded named date ranges for a window; powers the expectations span editor preview
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="from">Start of the window</param>
    /// <param name="till">End of the window</param>
    /// <param name="cronExpression">Optional cron expression to divide the window into ranges</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Named ranges covering the window</returns>
    [HttpGet("ranges")]
    [ProducesResponseType(typeof(IReadOnlyCollection<NamedRangeResponse>), 200)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 400)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> GetRanges(
        [FromRoute] Guid budgetId,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? till = null,
        [FromQuery] string? cronExpression = null,
        CancellationToken ct = default)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        if (!from.HasValue || !till.HasValue)
        {
            return BadRequest(new List<Error> { new("from and till are required") });
        }

        var rangesResult = rangeBuilder.GetRanges(from.Value.AsUtcFromApi(), till.Value.AsUtcFromApi(), cronExpression);
        if (rangesResult.IsFailed)
        {
            return BadRequest(rangesResult.Errors);
        }

        return Ok(rangesResult.Value.Select(r => mapper.ToResponse(r)).ToList());
    }

    /// <summary>
    /// Gets the expectations configured for the budget, with the budget version for optimistic concurrency
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Expectations of the budget</returns>
    [HttpGet("expectations")]
    [ProducesResponseType(typeof(ExpectationsResponse), 200)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> GetExpectations([FromRoute] Guid budgetId, CancellationToken ct)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        return Ok(mapper.ToResponse(budget));
    }

    /// <summary>
    /// Replaces all expectations of the budget (replace-all semantics, optimistic concurrency via the budget version)
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="request">Expectations to set</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>No content on success</returns>
    [HttpPut("expectations")]
    [ProducesResponseType(204)]
    [Consumes("application/json", "application/yaml", "text/yaml")]
    [ProducesResponseType(typeof(IEnumerable<Error>), 400)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> UpdateExpectations(
        [FromRoute] Guid budgetId,
        [FromBody] UpdateExpectationsRequest request,
        CancellationToken ct)
    {
        if (request.BudgetId != budgetId)
        {
            return BadRequest(new List<Error> { new($"Request budgetId {request.BudgetId} does not match route id {budgetId}") });
        }

        if (request.Expectations is null)
        {
            return BadRequest(new List<Error> { new("Expectations payload is required") });
        }

        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        var expectations = new List<Expectation>();
        foreach (var model in request.Expectations)
        {
            if (model is null)
            {
                continue;
            }

            var parseResult = mapper.FromRequest(model);
            if (parseResult.IsFailed)
            {
                return BadRequest(parseResult.Errors);
            }

            expectations.Add(parseResult.Value);
        }

        budget.SetExpectations(expectations);
        budget.Version = request.Version;

        var result = await mediator.Send(new SetExpectationsCommand(budget, expectations), ct);
        return result.IsSuccess ? NoContent() : BadRequest(result.Errors);
    }

    /// <summary>
    /// Gets the computed forecast: the whole logbook criteria tree with expected vs actual values
    /// per cron-generated range, plus warnings (e.g. expectations targeting unknown criteria)
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="from">Start of the window; defaults to the earliest expectation span bound</param>
    /// <param name="till">End of the window; defaults to the latest expectation span bound</param>
    /// <param name="cronExpression">Optional cron expression to divide the window into ranges</param>
    /// <param name="logbookCriteria">Optional name of the logbook criteria to use (default: the first one)</param>
    /// <param name="outputCurrency">Optional output currency for conversion</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Forecast with ranges, criteria tree rows and warnings</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ForecastResponse), 200)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 400)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> GetForecast(
        [FromRoute] Guid budgetId,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? till = null,
        [FromQuery] string? cronExpression = null,
        [FromQuery] string? logbookCriteria = null,
        [FromQuery] string? outputCurrency = null,
        CancellationToken ct = default)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        var selectedLogbookCriteria = SelectLogbookCriteria(budget, logbookCriteria);
        if (selectedLogbookCriteria is null)
        {
            return BadRequest(new List<Error>
            {
                new($"LogbookCriteria '{logbookCriteria}' was not found for this budget")
            });
        }

        if (!TryParseCurrency(outputCurrency, out var currency, out var currencyErrors))
        {
            return BadRequest(currencyErrors);
        }

        var windowResult = ResolveWindow(budget, from, till);
        if (windowResult.IsFailed)
        {
            return BadRequest(windowResult.Errors);
        }
        var window = windowResult.Value;

        var rangesResult = rangeBuilder.GetRanges(window.From, window.Till, cronExpression);
        if (rangesResult.IsFailed)
        {
            return BadRequest(rangesResult.Errors);
        }

        var ranges = rangesResult.Value.ToList();
        var rangeBounds = ranges.Select(r => (r.From, r.Till)).ToList();

        // The logbook provides the criteria tree with per-node sums; the forecast attaches
        // the expected values to the nodes targeted by expectations
        Expression<Func<TrackedOperation, bool>> filter = o => o.Budget.Id == budget.Id;
        filter = filter.CombineWith(o => o.Timestamp >= window.From);
        filter = filter.CombineWith(o => o.Timestamp < window.Till);

        var logbookResult = await mediator.Send(
            new CalcOperationsStatisticsQuery(selectedLogbookCriteria.GetCriterion(), filter, currency, true), ct);
        if (logbookResult.IsFailed)
        {
            return BadRequest(logbookResult.Errors);
        }

        var forecastResult = await mediator.Send(
            new GetForecastQuery(budget, selectedLogbookCriteria.GetCriterion(), rangeBounds, currency), ct);
        if (forecastResult.IsFailed)
        {
            return BadRequest(forecastResult.Errors);
        }

        var response = mapper.ToResponse(
            (CriteriaBasedLogbook)logbookResult.Value,
            forecastResult.Value,
            ranges,
            selectedLogbookCriteria,
            forecastResult.Reasons.Where(r => r is not IError).ToList());

        return Ok(response);
    }

    /// <summary>
    /// Computes the forecast for the given view parameters and stores it as a snapshot
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="request">Snapshot name and view parameters</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Stored snapshot with its version</returns>
    [HttpPost("snapshots")]
    [ProducesResponseType(typeof(SnapshotResponse), 201)]
    [Consumes("application/json", "application/yaml", "text/yaml")]
    [ProducesResponseType(typeof(IEnumerable<Error>), 400)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> SaveSnapshot(
        [FromRoute] Guid budgetId,
        [FromBody] SaveSnapshotRequest request,
        CancellationToken ct)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new List<Error> { new("Snapshot name is required") });
        }

        var selectedLogbookCriteria = SelectLogbookCriteria(budget, request.LogbookCriteria);
        if (selectedLogbookCriteria is null)
        {
            return BadRequest(new List<Error>
            {
                new($"LogbookCriteria '{request.LogbookCriteria}' was not found for this budget")
            });
        }

        if (!TryParseCurrency(request.OutputCurrency, out var currency, out var currencyErrors))
        {
            return BadRequest(currencyErrors);
        }

        var windowResult = ResolveWindow(budget,
            request.From == default ? null : request.From,
            request.Till == default ? null : request.Till);
        if (windowResult.IsFailed)
        {
            return BadRequest(windowResult.Errors);
        }
        var window = windowResult.Value;

        var rangesResult = rangeBuilder.GetRanges(window.From, window.Till, request.CronExpression);
        if (rangesResult.IsFailed)
        {
            return BadRequest(rangesResult.Errors);
        }

        var command = new SaveForecastSnapshotCommand(
            budget,
            selectedLogbookCriteria.GetCriterion(),
            request.Name,
            rangesResult.Value.Select(r => (r.From, r.Till)).ToList(),
            currency,
            window.From,
            window.Till);

        var result = await mediator.Send(command, ct);
        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var response = mapper.ToResponse(result.Value, budget);
        return CreatedAtAction(nameof(GetSnapshot), new { budgetId, id = result.Value.Id }, response);
    }

    /// <summary>
    /// Gets all snapshots stored for the budget
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Stored snapshots (newest first)</returns>
    [HttpGet("snapshots")]
    [ProducesResponseType(typeof(IReadOnlyCollection<SnapshotListItemResponse>), 200)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> ListSnapshots([FromRoute] Guid budgetId, CancellationToken ct)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        var snapshots = await mediator.Send(new ListForecastSnapshotsQuery(budgetId), ct);
        return Ok(snapshots.Select(mapper.ToListItemResponse).ToList());
    }

    /// <summary>
    /// Gets a stored snapshot with its rows rebuilt as the current logbook criteria tree
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="id">Snapshot ID</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Stored snapshot with its version</returns>
    [HttpGet("snapshots/{id:guid}")]
    [ProducesResponseType(typeof(SnapshotResponse), 200)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> GetSnapshot([FromRoute] Guid budgetId, [FromRoute] Guid id, CancellationToken ct)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        var result = await mediator.Send(new GetForecastSnapshotQuery(id), ct);
        if (result.IsFailed || result.Value.BudgetId != budgetId)
        {
            return SnapshotNotFound(id);
        }

        return Ok(mapper.ToResponse(result.Value, budget));
    }

    /// <summary>
    /// Removes a stored snapshot
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="id">Snapshot ID</param>
    /// <param name="version">Snapshot version for optimistic concurrency</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>No content on success</returns>
    [HttpDelete("snapshots/{id:guid}")]
    [ProducesResponseType(204)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 400)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> RemoveSnapshot(
        [FromRoute] Guid budgetId,
        [FromRoute] Guid id,
        [FromQuery] string? version = null,
        CancellationToken ct = default)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            return BadRequest(new List<Error> { new("version is required") });
        }

        var result = await mediator.Send(new GetForecastSnapshotQuery(id), ct);
        if (result.IsFailed || result.Value.BudgetId != budgetId)
        {
            return SnapshotNotFound(id);
        }

        var stored = result.Value;
        var snapshot = new TrackedForecastSnapshot(
            stored.Id,
            stored.BudgetId,
            stored.Name,
            stored.CreatedAt,
            stored.LogbookCriteriaName,
            stored.OutputCurrency,
            stored.From,
            stored.Till,
            stored.Cells)
        {
            Version = version
        };

        var removal = await mediator.Send(new RemoveForecastSnapshotCommand(snapshot), ct);
        return removal.IsSuccess ? NoContent() : BadRequest(removal.Errors);
    }

    /// <summary>
    /// Compares a stored snapshot with the freshly recomputed forecast over the snapshot's stored ranges;
    /// the current values are carried per cell, so no redundant top-level forecast is returned
    /// </summary>
    /// <param name="budgetId">Budget ID from route</param>
    /// <param name="id">Snapshot ID</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Per-cell previous vs current expected/actual values with the actual drift</returns>
    [HttpGet("snapshots/{id:guid}/comparison")]
    [ProducesResponseType(typeof(ForecastComparisonResponse), 200)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 400)]
    [ProducesResponseType(typeof(IEnumerable<Error>), 404)]
    public async Task<IActionResult> CompareSnapshotWithCurrent([FromRoute] Guid budgetId, [FromRoute] Guid id, CancellationToken ct)
    {
        var budget = await GetOwnedBudget(budgetId, ct);
        if (budget is null)
        {
            return BudgetNotFound(budgetId);
        }

        var snapshotResult = await mediator.Send(new GetForecastSnapshotQuery(id), ct);
        if (snapshotResult.IsFailed || snapshotResult.Value.BudgetId != budgetId)
        {
            return SnapshotNotFound(id);
        }

        var comparisonResult = await mediator.Send(new CompareForecastSnapshotQuery(id), ct);
        if (comparisonResult.IsFailed)
        {
            return BadRequest(comparisonResult.Errors);
        }

        return Ok(mapper.ToResponse(snapshotResult.Value, comparisonResult.Value, comparisonResult.Reasons));
    }

    private async Task<TrackedBudget?> GetOwnedBudget(Guid budgetId, CancellationToken ct)
    {
        var budgets = await mediator.Send(new ListOwnedBudgetsQuery(), ct);
        return budgets.FirstOrDefault(b => b.Id == budgetId);
    }

    private NotFoundObjectResult BudgetNotFound(Guid budgetId) =>
        NotFound(new List<Error> { new($"Budget with ID {budgetId} not found or access denied") });

    private NotFoundObjectResult SnapshotNotFound(Guid id) =>
        NotFound(new List<Error> { new($"Snapshot with ID {id} not found or access denied") });

    private static LogbookCriteria? SelectLogbookCriteria(TrackedBudget budget, string? logbookCriteria) =>
        string.IsNullOrWhiteSpace(logbookCriteria)
            ? budget.LogbookCriteria.FirstOrDefault()
            : budget.LogbookCriteria.FirstOrDefault(c => c.Description.Equals(logbookCriteria, StringComparison.OrdinalIgnoreCase));

    private static bool TryParseCurrency(string? outputCurrency, out NMoneys.Currency? currency, [NotNullWhen(false)] out List<Error>? errors)
    {
        currency = null;
        errors = null;
        if (string.IsNullOrWhiteSpace(outputCurrency))
        {
            return true;
        }

        try
        {
            currency = NMoneys.Currency.Get(outputCurrency);
            return true;
        }
        catch (Exception ex)
        {
            errors = [new Error($"Invalid currency code: {outputCurrency}. {ex.Message}")];
            return false;
        }
    }

    /// <summary>
    /// Resolves the forecast window: explicit bounds win; otherwise the overall bounds of the
    /// budget expectations are used, and when neither is available the window is unbounded.
    /// </summary>
    private static Result<(DateTime From, DateTime Till)> ResolveWindow(TrackedBudget budget, DateTime? from, DateTime? till)
    {
        var bounded = budget.Expectations.Where(e => !e.IsEmpty).ToList();

        var fromDate = from?.AsUtcFromApi() ?? (bounded.Count > 0 ? bounded.Min(e => e.From) : null);
        var tillDate = till?.AsUtcFromApi() ?? (bounded.Count > 0 ? bounded.Max(e => e.Till) : null);

        if (fromDate is null || tillDate is null)
        {
            return Result.Fail<(DateTime, DateTime)>("from and till are required when the budget has no expectations with date spans");
        }

        return Result.Ok((fromDate.Value, tillDate.Value));
    }
}
