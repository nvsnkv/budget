using FluentResults;

namespace NVs.Budget.Domain.Errors;

public class CriterionNotFoundWarning(string targetCriterion) : IReason
{
    public string Message => "Criterion targeted by an expectation was not found in the logbook";
    public Dictionary<string, object> Metadata { get; } = new() { { nameof(targetCriterion), targetCriterion } };
}
