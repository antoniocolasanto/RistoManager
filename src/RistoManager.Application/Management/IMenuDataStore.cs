using RistoManager.Core.Domain;

namespace RistoManager.Application.Management;

public interface IMenuDataStore
{
    Task<IReadOnlyList<MenuDish>> ListAsync(bool includeArchived, CancellationToken token);
    Task<MenuDish?> FindAsync(Guid id, CancellationToken token);
    Task SaveAsync(MenuDish dish, int? previousRevision, CancellationToken token);
}
