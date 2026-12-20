using FluentResults;
using MediatR;
using NVs.Budget.Application.Contracts.Services;
using NVs.Budget.Application.Contracts.UseCases.Forecasting;

namespace NVs.Budget.Application.UseCases.Forecasting;

internal class SetExpectationsCommandHandler(IAccountant accountant) : IRequestHandler<SetExpectationsCommand, Result>
{
    public Task<Result> Handle(SetExpectationsCommand request, CancellationToken cancellationToken) =>
        accountant.SetExpectations(request.Budget, request.Expectations, cancellationToken);
}
