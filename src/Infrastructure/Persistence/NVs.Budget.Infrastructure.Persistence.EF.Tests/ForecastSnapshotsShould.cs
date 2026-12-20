using FluentAssertions;
using FluentResults.Extensions.FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NMoneys;
using NVs.Budget.Application.Contracts.Criteria;
using NVs.Budget.Application.Contracts.Entities.Accounting;
using NVs.Budget.Domain.Entities.Forecasting;
using NVs.Budget.Infrastructure.Persistence.EF.Repositories;
using NVs.Budget.Infrastructure.Persistence.EF.Tests.Fixtures;

namespace NVs.Budget.Infrastructure.Persistence.EF.Tests;

[Collection(nameof(DatabaseCollectionFixture))]
public class ForecastSnapshotsShould(DbContextManager manager) : IClassFixture<DbContextManager>
{
    private readonly ForecastSnapshotsRepository _repo = new(manager.PersistenceMapper, manager.GetDbBudgetContext(), new VersionGenerator());

    [Fact]
    public async Task RegisterAndGetSnapshotWithCells()
    {
        var budget = manager.TestData.Budgets.First();
        var snapshot = CreateSnapshot(budget, "end of winter");

        var registered = await _repo.Register(snapshot, CancellationToken.None);
        registered.Should().BeSuccess();
        registered.Value.Version.Should().NotBeNullOrEmpty();

        var found = await _repo.Get(registered.Value.Id, CancellationToken.None);
        found.Should().BeSuccess();
        found.Value.Should().BeEquivalentTo(snapshot, o => o.ComparingByMembers<ForecastSnapshot>());

        var listed = await _repo.GetByBudgetId(budget.Id, CancellationToken.None);
        listed.Should().ContainSingle().Which.Should().BeEquivalentTo(snapshot, o => o.ComparingByMembers<ForecastSnapshot>());
    }

    [Fact]
    public async Task NotRegisterSnapshotsForUnknownBudgets()
    {
        var stranger = new TrackedBudget(Guid.NewGuid(), "nowhere", manager.TestData.Owners, [], [], [LogbookCriteria.Universal]);
        var result = await _repo.Register(CreateSnapshot(stranger, "orphan"), CancellationToken.None);

        result.Should().BeFailure();
    }

    [Fact]
    public async Task NotFindUnregisteredSnapshots()
    {
        var found = await _repo.Get(Guid.NewGuid(), CancellationToken.None);
        found.Should().BeFailure();
    }

    [Fact]
    public async Task RemoveSnapshotWhenVersionsMatch()
    {
        var budget = manager.TestData.Budgets.Skip(1).First();
        var registered = await _repo.Register(CreateSnapshot(budget, "removable"), CancellationToken.None);
        registered.Should().BeSuccess();

        var removal = await _repo.Remove(registered.Value, CancellationToken.None);
        removal.Should().BeSuccess();

        var found = await _repo.Get(registered.Value.Id, CancellationToken.None);
        found.Should().BeFailure("removed snapshots must not be returned");
    }

    [Fact]
    public async Task RefuseToRemoveSnapshotWhenVersionsDiffer()
    {
        var budget = manager.TestData.Budgets.Skip(2).First();
        var registered = await _repo.Register(CreateSnapshot(budget, "protected"), CancellationToken.None);
        registered.Should().BeSuccess();

        var stale = AsTracked(registered.Value, "outdated-version");
        var removal = await _repo.Remove(stale, CancellationToken.None);
        removal.Should().BeFailure();

        var found = await _repo.Get(registered.Value.Id, CancellationToken.None);
        found.Should().BeSuccess("snapshots protected by a version mismatch must stay in place");
    }

    [Fact]
    public async Task RemoveSnapshotsWhenBudgetIsDeleted()
    {
        var budget = manager.TestData.Budgets.Last();
        var registered = await _repo.Register(CreateSnapshot(budget, "doomed by cascade"), CancellationToken.None);
        registered.Should().BeSuccess();

        // budgets are soft-deleted through the repository; the FK cascade guards hard removals
        var probe = manager.GetDbBudgetContext();
        var stored = await probe.Budgets.SingleAsync(b => b.Id == budget.Id);
        probe.Budgets.Remove(stored);
        await probe.SaveChangesAsync();

        var found = await _repo.Get(registered.Value.Id, CancellationToken.None);
        found.Should().BeFailure("snapshot rows must follow their budget on removal");
    }

    private static ForecastSnapshot CreateSnapshot(TrackedBudget budget, string name) => new(
        Guid.NewGuid(),
        budget.Id,
        name,
        new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc),
        "Everyone",
        Currency.Get(CurrencyIsoCode.EUR),
        new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
        [
            new SnapshotCell("Rent", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), new Money(-100m, CurrencyIsoCode.EUR), new Money(-100m, CurrencyIsoCode.EUR), new Money(0m, CurrencyIsoCode.EUR), true),
            new SnapshotCell("Rent", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), null, new Money(-90m, CurrencyIsoCode.EUR), new Money(10m, CurrencyIsoCode.EUR), false),
            new SnapshotCell("Food", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc), new Money(-250m, CurrencyIsoCode.EUR), new Money(-300m, CurrencyIsoCode.EUR), null, null)
        ]);

    private static TrackedForecastSnapshot AsTracked(ForecastSnapshot snapshot, string version) => new(
        snapshot.Id, snapshot.BudgetId, snapshot.Name, snapshot.CreatedAt, snapshot.LogbookCriteriaName,
        snapshot.OutputCurrency, snapshot.From, snapshot.Till, snapshot.Cells)
    {
        Version = version
    };
}
