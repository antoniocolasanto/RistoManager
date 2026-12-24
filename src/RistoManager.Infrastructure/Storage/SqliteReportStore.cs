using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Management;
using System.Text;

namespace RistoManager.Infrastructure.Storage;

internal sealed class SqliteReportStore(IDbContextFactory<RistoManagerDbContext> factory) : IReportStore
{
    public Task<ReportData> ReadAsync(DateOnly from, DateOnly to, CancellationToken token) => Task.Run(() =>
    {
        using var db = factory.CreateDbContext();
        db.Database.OpenConnection();
        using var snapshot = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: true);
        db.Database.UseTransaction(snapshot);
        var lines = from item in db.PurchaseItems.AsNoTracking()
                    join purchase in db.Purchases on item.PurchaseId equals purchase.Id
                    where purchase.PurchaseDate <= to
                    select new { Item = item, purchase.PurchaseDate, purchase.SupplierId,
                        purchase.CreatedAtUtc, purchase.DocumentReference };
        // Include only the last prior purchase day per ingredient. Same-day ties are resolved in C#.
        var prior = lines.Where(l => l.PurchaseDate < from).GroupBy(l => l.Item.IngredientId)
            .Select(g => new { IngredientId = g.Key, Day = g.Max(p => p.PurchaseDate) });
        var observations = (from line in lines
                            join supplier in db.Suppliers on line.SupplierId equals supplier.Id
                            join baseline in prior on line.Item.IngredientId equals baseline.IngredientId into previous
                            from last in previous.DefaultIfEmpty()
                            where line.PurchaseDate >= @from || line.PurchaseDate == last.Day
                            select new PurchaseObservation(line.PurchaseDate, line.CreatedAtUtc, supplier.Id,
                                supplier.Name, line.DocumentReference, line.Item)).ToArray();
        token.ThrowIfCancellationRequested();
        var expenses = db.Expenses.AsNoTracking().Where(e => !e.IsVoided && e.Date >= from && e.Date <= to)
            .OrderByDescending(e => e.Date).ThenBy(e => e.Category).ToArray();
        var menu = db.MenuDishes.AsNoTracking().Where(d => !d.IsArchived).ToArray();
        var active = menu.Select(d => d.RecipeId).Distinct().ToArray();
        var versions = db.RecipeVersions.AsNoTracking().Include(v => v.Lines)
            .Where(v => active.Contains(v.RecipeId) && v.EffectiveFrom <= to &&
                !db.RecipeVersions.Any(next => next.RecipeId == v.RecipeId && next.EffectiveFrom <= to &&
                     next.VersionNumber > v.VersionNumber)).ToArray();
        snapshot.Commit();
        return new ReportData(observations, expenses, menu, versions);
    }, token);

    public async Task ExportAsync(string path, string csv, CancellationToken token)
    {
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Salvare il report con estensione .csv.");
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using var writer = new StreamWriter(file, new UTF8Encoding(true));
        await writer.WriteAsync(csv.AsMemory(), token);
    }
}
