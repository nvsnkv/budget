using FluentResults;

namespace NVs.Budget.Domain.Errors;

public class InvalidExpectationError(ArgumentException exception) : IError
{
    public string Message => exception.Message;
    public Dictionary<string, object> Metadata { get; } = new() { { nameof(ArgumentException.ParamName), exception.ParamName ?? string.Empty } };
    public List<IError> Reasons { get; } = new();
}
