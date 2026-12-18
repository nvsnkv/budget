using System.Linq.Expressions;
using NMoneys;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Entities.Budgets;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Domain.Entities.Operations;
using NVs.Budget.Domain.ValueObjects;
using NVs.Budget.Utilities.Expressions;

namespace NVs.Budget.Infrastructure.Persistence.EF.Entities;

internal sealed class PersistenceMapper(ReadableExpressionsParser parser)
{
    public static readonly IReadOnlyDictionary<Type, Type> TypeMappings = new Dictionary<Type, Type>
    {
        { typeof(Money), typeof(StoredMoney) },
        { typeof(Tag), typeof(StoredTag) },
        { typeof(Owner), typeof(StoredOwner) },
        { typeof(TrackedOwner), typeof(StoredOwner) },
        { typeof(TrackedBudget), typeof(StoredBudget) },
        { typeof(TrackedOperation), typeof(StoredOperation) },
        { typeof(ExchangeRate), typeof(StoredRate) },
        { typeof(TrackedTransfer), typeof(StoredTransfer) },
        { typeof(TrackedForecastSnapshot), typeof(StoredForecastSnapshot) }
    };

    public StoredMoney ToStored(Money money) => new(money.Amount, money.CurrencyCode);

    public Money ToMoney(StoredMoney stored) => new(stored.Amount, Currency.Get(stored.CurrencyCode));

    public StoredTag ToStored(Tag tag) => new(tag.Value);

    public Tag ToTag(StoredTag stored) => new(stored.Value);

    public StoredOwner ToStored(Owner owner) => new(owner.Id, owner.Name);

    public Owner ToOwner(StoredOwner stored) => new(stored.Id, stored.Name);

    public StoredOwner ToStored(TrackedOwner owner)
    {
        var stored = new StoredOwner(owner.Id, owner.Name) { Version = owner.Version };
        return stored;
    }

    public TrackedOwner ToTrackedOwner(StoredOwner stored) => new(stored.Id, stored.Name) { Version = stored.Version };

    public StoredBudget ToStored(Domain.Entities.Budgets.Budget budget)
    {
        var stored = new StoredBudget(budget.Id, budget.Name);
        foreach (var owner in budget.Owners)
        {
            stored.Owners.Add(ToStored(owner));
        }

        return stored;
    }

    public Domain.Entities.Budgets.Budget ToBudget(StoredBudget stored) => new(stored.Id, stored.Name, stored.Owners.Select(ToOwner));

    public StoredBudget ToStored(TrackedBudget budget)
    {
        var stored = new StoredBudget(budget.Id, budget.Name) { Version = budget.Version };
        foreach (var owner in budget.Owners)
        {
            stored.Owners.Add(ToStored(owner));
        }

        foreach (var criterion in budget.TaggingCriteria)
        {
            stored.TaggingCriteria.Add(ToStored(criterion));
        }

        foreach (var criterion in budget.TransferCriteria)
        {
            stored.TransferCriteria.Add(ToStored(criterion));
        }

        stored.LogbookCriteria.Clear();
        foreach (var criterion in budget.LogbookCriteria)
        {
            stored.LogbookCriteria.Add(ToStored(criterion));
        }

        stored.Expectations.Clear();
        foreach (var expectation in budget.Expectations)
        {
            stored.Expectations.Add(ToStored(expectation));
        }

        return stored;
    }

    public TrackedBudget ToTrackedBudget(StoredBudget stored) => new(
        stored.Id,
        stored.Name,
        stored.Owners.Select(ToOwner),
        stored.TaggingCriteria.Select(ToTaggingCriterion),
        stored.TransferCriteria.Select(ToTransferCriterion),
        stored.LogbookCriteria.Select(ToLogbookCriteria),
        stored.Expectations.Select(ToExpectation)
    )
    {
        Version = stored.Version
    };

    public StoredOperation ToStored(Operation operation)
    {
        var stored = new StoredOperation(operation.Id, operation.Timestamp, operation.Description, operation.Notes)
        {
            Amount = ToStored(operation.Amount),
            Budget = ToStored(operation.Budget),
            Tags = operation.Tags.Select(ToStored).ToList(),
            Attributes = new Dictionary<string, object>(operation.Attributes)
        };

        return stored;
    }

    public StoredOperation ToStored(TrackedOperation operation)
    {
        var stored = new StoredOperation(
            operation.Id,
            operation.Timestamp.ToUniversalTime(),
            operation.Description,
            operation.Notes)
        {
            Amount = ToStored(operation.Amount),
            Budget = ToStored(operation.Budget),
            Tags = operation.Tags.Select(ToStored).ToList(),
            Attributes = new Dictionary<string, object>(operation.Attributes),
            Version = operation.Version
        };

        return stored;
    }

    public TrackedOperation ToTrackedOperation(StoredOperation stored) => new(
        stored.Id,
        SpecifyUtc(stored.Timestamp),
        ToMoney(stored.Amount),
        stored.Description,
        stored.Notes,
        ToBudget(stored.Budget),
        stored.Tags.Select(ToTag),
        stored.Attributes
    )
    {
        Version = stored.Version
    };

    public Operation ToOperation(StoredOperation stored) => new(
        stored.Id,
        SpecifyUtc(stored.Timestamp),
        ToMoney(stored.Amount),
        stored.Description,
        stored.Notes,
        ToBudget(stored.Budget),
        stored.Tags.Select(ToTag),
        stored.Attributes
    );

    public StoredTaggingCriterion ToStored(TaggingCriterion criterion) => new()
    {
        Tag = criterion.Tag.ToString(),
        Condition = criterion.Condition.ToString()
    };

    public TaggingCriterion ToTaggingCriterion(StoredTaggingCriterion stored) => new(
        parser.ParseUnaryConversion<TrackedOperation>(stored.Tag).Value,
        parser.ParseUnaryPredicate<TrackedOperation>(stored.Condition).Value
    );

    public StoredTransferCriterion ToStored(TransferCriterion criterion) => new()
    {
        Accuracy = criterion.Accuracy,
        Comment = criterion.Comment,
        Criterion = criterion.Criterion.ToString()
    };

    public TransferCriterion ToTransferCriterion(StoredTransferCriterion stored) => new(
        stored.Accuracy,
        stored.Comment,
        parser.ParseBinaryPredicate<TrackedOperation, TrackedOperation>(stored.Criterion).Value
    );

    public StoredLogbookCriteria ToStored(LogbookCriteria criteria) => new()
    {
        Description = criteria.Description,
        Subcriteria = criteria.Subcriteria?.Select(ToStored).ToList(),
        Type = criteria.Type,
        Tags = criteria.Tags?.Select(ToStored).ToList(),
        Substitution = criteria.Substitution?.ToString(),
        Criteria = criteria.Criteria?.ToString(),
        IsUniversal = criteria.IsUniversal,
        Precondition = criteria.Precondition?.ToString(),
        Note = criteria.Note
    };

    public LogbookCriteria ToLogbookCriteria(StoredLogbookCriteria stored) => new(
        stored.Description,
        stored.Subcriteria?.Select(ToLogbookCriteria).ToList(),
        stored.Type,
        stored.Tags?.Select(ToTag).ToList(),
        stored.Substitution is null ? null : parser.ParseUnaryConversion<Operation>(stored.Substitution).Value,
        stored.Criteria is null ? null : parser.ParseUnaryPredicate<Operation>(stored.Criteria).Value,
        stored.IsUniversal,
        stored.Precondition is null ? null : parser.ParseUnaryPredicate<Operation>(stored.Precondition).Value,
        stored.Note
    );

    public StoredExpectation ToStored(Expectation expectation) => new()
    {
        TargetCriterion = expectation.TargetCriterion,
        Note = expectation.Note,
        Spans = expectation.Spans.Select(ToStored).ToList()
    };

    public StoredExpectedSpan ToStored(ExpectedSpan span) => new()
    {
        From = span.From,
        Till = span.Till,
        Amount = span.Amount.Amount,
        CurrencyCode = span.Amount.CurrencyCode.ToString(),
        Tolerance = span.Tolerance
    };

    public Expectation ToExpectation(StoredExpectation stored) => new(
        stored.TargetCriterion,
        stored.Spans.Select(ToExpectedSpan),
        stored.Note
    );

    public ExpectedSpan ToExpectedSpan(StoredExpectedSpan stored) => new(
        stored.From,
        stored.Till,
        new Money(stored.Amount, Currency.Get(stored.CurrencyCode)),
        stored.Tolerance
    );

    public StoredForecastSnapshot ToStored(ForecastSnapshot snapshot) => new(snapshot.Id, snapshot.BudgetId, snapshot.Name)
    {
        CreatedAt = snapshot.CreatedAt,
        LogbookCriteriaName = snapshot.LogbookCriteriaName,
        OutputCurrency = snapshot.OutputCurrency?.IsoCode.ToString(),
        From = snapshot.From,
        Till = snapshot.Till,
        Cells = snapshot.Cells.Select(ToStored).ToList()
    };

    public StoredSnapshotCell ToStored(SnapshotCell cell) => new()
    {
        TargetCriterion = cell.TargetCriterion,
        From = cell.From,
        Till = cell.Till,
        ExpectedAmount = cell.Expected?.Amount,
        ExpectedCurrencyCode = cell.Expected?.CurrencyCode.ToString(),
        ActualAmount = cell.Actual.Amount,
        ActualCurrencyCode = cell.Actual.CurrencyCode.ToString(),
        DeviationAmount = cell.Deviation?.Amount,
        DeviationCurrencyCode = cell.Deviation?.CurrencyCode.ToString(),
        IsMatched = cell.IsMatched
    };

    public TrackedForecastSnapshot ToTrackedForecastSnapshot(StoredForecastSnapshot stored) => new(
        stored.Id,
        stored.BudgetId,
        stored.Name,
        SpecifyUtc(stored.CreatedAt),
        stored.LogbookCriteriaName,
        stored.OutputCurrency is null ? null : Currency.Get(stored.OutputCurrency),
        SpecifyUtc(stored.From),
        SpecifyUtc(stored.Till),
        stored.Cells.Select(ToSnapshotCell)
    )
    {
        Version = stored.Version
    };

    public SnapshotCell ToSnapshotCell(StoredSnapshotCell stored) => new(
        stored.TargetCriterion,
        SpecifyUtc(stored.From),
        SpecifyUtc(stored.Till),
        ToNullableMoney(stored.ExpectedAmount, stored.ExpectedCurrencyCode),
        new Money(stored.ActualAmount, Currency.Get(stored.ActualCurrencyCode)),
        ToNullableMoney(stored.DeviationAmount, stored.DeviationCurrencyCode),
        stored.IsMatched
    );

    private static Money? ToNullableMoney(decimal? amount, string? currencyCode) =>
        amount.HasValue && currencyCode is not null
            ? new Money(amount.Value, Currency.Get(currencyCode))
            : null;

    public StoredTransfer ToStored(TrackedTransfer transfer)
    {
        var stored = new StoredTransfer(transfer.Comment)
        {
            Fee = ToStored(transfer.Fee),
            Source = ToStored(transfer.Source),
            Sink = ToStored(transfer.Sink),
            StartedAt = transfer.StartedAt.ToUniversalTime(),
            CompletedAt = transfer.CompletedAt.ToUniversalTime()
        };

        return stored;
    }

    public TrackedTransfer ToTrackedTransfer(StoredTransfer stored)
    {
        var source = ToOperation(stored.Source);
        var sink = ToOperation(stored.Sink);
        var fee = ToMoney(stored.Fee);

        // recorded transfers are always confirmed by the user, hence reported as exact
        return fee.Amount == 0 && source.Amount.HasSameCurrencyAs(sink.Amount)
            ? new TrackedTransfer(source, sink, stored.Comment) { Accuracy = DetectionAccuracy.Exact }
            : new TrackedTransfer(source, sink, fee, stored.Comment) { Accuracy = DetectionAccuracy.Exact };
    }

    public StoredRate ToStored(ExchangeRate rate) => new(
        rate.AsOf,
        rate.From.IsoCode,
        rate.To.IsoCode,
        rate.Rate);

    public ExchangeRate? ToExchangeRate(StoredRate? stored) => stored is null
        ? null
        : new ExchangeRate(
            stored.AsOf,
            Currency.Get(stored.From),
            Currency.Get(stored.To),
            stored.Rate);

    private static DateTime SpecifyUtc(DateTime timestamp) => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
}
