using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Management;

namespace RistoManager.Infrastructure.Storage;

internal static class LatestPurchaseRows
{
    // Both queries run inside the caller's read transaction, with an inclusive cutoff.
    public static PurchaseObservation[] Read(RistoManagerDbContext db, Guid[] required, DateOnly cutoff, CancellationToken token)
    {
        if (required.Length == 0) return [];
        token.ThrowIfCancellationRequested();
        var observations = new List<PurchaseObservation>();
        var lines = from purchase in db.Purchases.AsNoTracking()
                    join item in db.PurchaseItems on purchase.Id equals item.PurchaseId
                    join supplier in db.Suppliers on purchase.SupplierId equals supplier.Id
                    select new { purchase.PurchaseDate, purchase.CreatedAtUtc, purchase.DocumentReference,
                        purchase.SupplierId, supplier.Name, Item = item };
        if (required.Length > 100)
        {
            // On wide catalogs avoid a backwards search for each rarely purchased ingredient.
            var prior = from item in db.PurchaseItems
                        join purchase in db.Purchases on item.PurchaseId equals purchase.Id
                        where purchase.PurchaseDate <= cutoff
                        group purchase by item.IngredientId into g
                        select new { IngredientId = g.Key, Day = g.Max(p => p.PurchaseDate) };
            var needed = required.ToHashSet();
            observations.AddRange((from line in lines
                                   join baseline in prior on new { line.Item.IngredientId, Day = line.PurchaseDate } equals baseline
                                   select new PurchaseObservation(line.PurchaseDate, line.CreatedAtUtc, line.SupplierId,
                                       line.Name, line.DocumentReference, line.Item)).AsEnumerable()
                .Where(p => needed.Contains(p.Item.IngredientId)));
        }
        else
        {
            token.ThrowIfCancellationRequested();
            var prior = from ingredient in db.Ingredients
                        where required.Contains(ingredient.Id)
                        select new { ingredient.Id, Day = (from purchase in db.Purchases
                            where purchase.PurchaseDate <= cutoff && purchase.Items.Any(i => i.IngredientId == ingredient.Id)
                            orderby purchase.PurchaseDate descending
                            select (DateOnly?)purchase.PurchaseDate).FirstOrDefault() };
            var days = prior.ToDictionary(x => x.Id, x => x.Day);
            var dates = days.Values.OfType<DateOnly>().Distinct().ToArray();
            // Preserve all same-day ties for the deterministic C# ordering.
            observations.AddRange(lines.Where(l => dates.Contains(l.PurchaseDate) && required.Contains(l.Item.IngredientId))
                .Select(l => new PurchaseObservation(l.PurchaseDate, l.CreatedAtUtc, l.SupplierId,
                    l.Name, l.DocumentReference, l.Item)).AsEnumerable()
                .Where(p => days[p.Item.IngredientId] == p.Date));
        }
        token.ThrowIfCancellationRequested();
        return observations.GroupBy(row => row.Item.IngredientId)
            .Select(g => g.MaxBy(row => (row.Date, row.Created, row.Item.RecordedAtUtc, row.Item.LineNumber, row.Item.PurchaseId))!)
            .ToArray();
    }
}
