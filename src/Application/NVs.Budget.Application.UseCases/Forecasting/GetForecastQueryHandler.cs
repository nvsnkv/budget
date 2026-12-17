using FluentResults;
using MediatR;
using NVs.Budget.Application.Contracts.Queries;
using NVs.Budget.Application.Contracts.Services;
using NVs.Budget.Application.Contracts.UseCases.Forecasting;
using NVs.Budget.Domain.Aggregates;

namespace NVs.Budget.Application.UseCases.Forecasting;

internal class GetForecastQueryHandler(IReckoner reckoner) : IRequestHandler<GetForecastQuery, Result<Forecast>>
{
    public Task<Result<Forecast>> Handle(GetForecastQuery request, CancellationToken cancellationToken)
    {
        var query = new ForecastQuery(
            request.LogbookCriterion,
            request.Budget.Expectations,
            request.Ranges,
            request.OutputCurrency
        );

        return reckoner.GetForecast(query, cancellationToken);
    }
}
