using FluentResults;
using NMoneys;
using NVs.Budget.Domain.Errors;

namespace NVs.Budget.Domain.Entities.Forecasting;

public class Expectation
{
    private readonly List<ExpectedSpan> _spans;

    public Expectation(string targetCriterion, IEnumerable<ExpectedSpan> spans, string? note = null)
    {
        if (string.IsNullOrEmpty(targetCriterion))
        {
            throw new ArgumentException("Target criterion is not set!", nameof(targetCriterion));
        }

        _spans = spans.OrderBy(s => s.From).ToList();

        for (var i = 1; i < _spans.Count; i++)
        {
            if (_spans[i - 1].Overlaps(_spans[i]))
            {
                throw new ArgumentException("Spans of an expectation must not overlap!", nameof(spans));
            }
        }

        if (_spans.Select(s => s.Amount.GetCurrency()).Distinct().Skip(1).Any())
        {
            throw new ArgumentException("Spans of an expectation must be set in the same currency!", nameof(spans));
        }

        TargetCriterion = targetCriterion;
        Note = note;
    }

    public string TargetCriterion { get; }

    /// <summary>
    /// Optional free-form explanation of the expectation, shown to the user (e.g. a hint in the forecast view).
    /// Unlike <see cref="TargetCriterion"/>, which references a logbook criterion, the note is purely informational.
    /// </summary>
    public string? Note { get; }

    public IReadOnlyList<ExpectedSpan> Spans => _spans.AsReadOnly();

    public bool IsEmpty => !_spans.Any();

    public DateTime From => _spans.FirstOrDefault()?.From ?? DateTime.MinValue;

    public DateTime Till => _spans.LastOrDefault()?.Till ?? DateTime.MaxValue;

    public Money Sum => _spans.Any() ? _spans.Select(s => s.Amount).Aggregate((left, right) => left + right) : Money.Zero();

    public Expectation this[DateTime from, DateTime till] => new(TargetCriterion, _spans.Where(s => s.Overlaps(from, till)), Note);

    public static Result<Expectation> Create(string targetCriterion, IEnumerable<ExpectedSpan> spans, string? note = null)
    {
        try
        {
            return Result.Ok(new Expectation(targetCriterion, spans, note));
        }
        catch (ArgumentException e)
        {
            return Result.Fail(new InvalidExpectationError(e));
        }
    }
}
