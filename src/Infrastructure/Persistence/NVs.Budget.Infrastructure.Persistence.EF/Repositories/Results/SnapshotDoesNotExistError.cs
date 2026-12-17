namespace NVs.Budget.Infrastructure.Persistence.EF.Repositories.Results;

internal class SnapshotDoesNotExistError(Guid id) : ErrorBase("Forecast snapshot with given id does not exist!", new Dictionary<string, object>
{
    { nameof(id), id }
});
