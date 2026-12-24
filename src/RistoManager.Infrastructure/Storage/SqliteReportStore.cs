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
        token.ThrowIfCancellationRequested();
        var expenses = db.Expenses.AsNoTracking().Where(e => !e.IsVoided && e.Date >= from && e.Date <= to)
            .OrderByDescending(e => e.Date).ThenBy(e => e.Category).ToArray();
        var menu = db.MenuDishes.AsNoTracking().Where(d => !d.IsArchived).ToArray();
        var active = menu.Select(d => d.RecipeId).Distinct().ToArray();
        var versions = db.RecipeVersions.AsNoTracking().Include(v => v.Lines)
            .Where(v => active.Contains(v.RecipeId) && v.EffectiveFrom <= to &&
                !db.RecipeVersions.Any(next => next.RecipeId == v.RecipeId && next.EffectiveFrom <= to &&
                     next.VersionNumber > v.VersionNumber)).ToArray();
        token.ThrowIfCancellationRequested();
        var lines = from purchase in db.Purchases.AsNoTracking()
                    join item in db.PurchaseItems on purchase.Id equals item.PurchaseId
                    join supplier in db.Suppliers on purchase.SupplierId equals supplier.Id
                    select new { purchase.PurchaseDate, purchase.CreatedAtUtc, purchase.DocumentReference,
                        purchase.SupplierId, supplier.Name, Item = item };
        var observations = lines.Where(l => l.PurchaseDate >= from && l.PurchaseDate <= to)
            .Select(l => new PurchaseObservation(l.PurchaseDate, l.CreatedAtUtc, l.SupplierId,
                l.Name, l.DocumentReference, l.Item)).ToList();
        // Only ingredients in the report or in active recipes need an earlier price.
        var required = observations.Select(p => p.Item.IngredientId)
            .Concat(versions.SelectMany(v => v.Lines).Select(l => l.IngredientId)).Distinct().ToArray();
        if (from > DateOnly.MinValue)
            observations.AddRange(LatestPurchaseRows.Read(db, required, from.AddDays(-1), token));
        snapshot.Commit();
        return new ReportData(observations, expenses, menu, versions);
    }, token);

    public async Task ExportAsync(string path, string csv, CancellationToken token)
    {
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Salvare il report con estensione .csv.");
        var target = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".report-{Guid.NewGuid():N}.tmp");
        token.ThrowIfCancellationRequested();
        var created = false;
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                await using var writer = new StreamWriter(file, new UTF8Encoding(true));
                await writer.WriteAsync(csv.AsMemory(), token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: false);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }
}
