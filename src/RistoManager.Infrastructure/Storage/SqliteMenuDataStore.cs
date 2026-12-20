using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage;

internal sealed class SqliteMenuDataStore(IDbContextFactory<RistoManagerDbContext> factory) : IMenuDataStore
{
    public Task<IReadOnlyList<MenuDish>> ListAsync(bool includeArchived, CancellationToken token) =>
        Task.Run<IReadOnlyList<MenuDish>>(() =>
        {
            using var db = factory.CreateDbContext();
            return db.MenuDishes.AsNoTracking().Where(d => includeArchived || !d.IsArchived)
                .OrderBy(d => d.Name).ThenBy(d => d.Id).ToArray();
        }, token);

    public Task<MenuDish?> FindAsync(Guid id, CancellationToken token) =>
        Task.Run(() =>
        {
            using var db = factory.CreateDbContext();
            return db.MenuDishes.AsNoTracking().SingleOrDefault(d => d.Id == id);
        }, token);

    public Task SaveAsync(MenuDish dish, int? previousRevision, CancellationToken token) =>
        Task.Run(() =>
        {
            using var db = factory.CreateDbContext();
            if (previousRevision is int revision)
                db.MenuDishes.Update(dish).Property(d => d.Revision).OriginalValue = revision;
            else
                db.MenuDishes.Add(dish);

            try
            {
                db.SaveChanges();
            }
            catch (DbUpdateConcurrencyException error)
            {
                throw new InvalidOperationException("Piatto modificato altrove. Ricaricare il menu.", error);
            }
        }, token);
}
