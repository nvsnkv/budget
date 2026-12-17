using FluentResults;
using MediatR;
using NVs.Budget.Application.Contracts.Queries;
using NVs.Budget.Application.Contracts.Services;
using NVs.Budget.Application.Contracts.UseCases.Forecasting;
using NVs.Budget.Domain.Entities.Forecasting;

namespace NVs.Budget.Application.UseCases.Forecasting;

internal class SaveForecastSnapshotCommandHandler(IReckoner reckoner, IAccountant accountant)
    : IRequestHandler<SaveForecastSnapshotCommand, Result<ForecastSnapshot>>
{
    public async Task<Result<ForecastSnapshot>> Handle(SaveForecastSnapshotCommand request, CancellationToken cancellationToken)
    {
        var forecastResult = await reckoner.GetForecast(
            new ForecastQuery(
                request.LogbookCriterion,
                request.Budget.Expectations,
                request.Ranges,
                request.OutputCurrency
            ),
            cancellationToken);

        if (forecastResult.IsFailed)
        {
            return Result.Fail<ForecastSnapshot>(forecastResult.Errors);
        }

        var snapshot = ForecastSnapshot.Capture(
            forecastResult.Value,
            request.Budget.Id,
            request.Name,
            request.LogbookCriterion.Description,
            request.OutputCurrency,
            request.From,
            request.Till);

        var saved = await accountant.SaveSnapshot(snapshot, cancellationToken);
        return saved.WithReasons(forecastResult.Reasons);
    }
}
