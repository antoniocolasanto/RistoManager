using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;

namespace RistoManager.Infrastructure.Storage;

/// <summary>SQLite persistence for inventory and purchasing. Every call owns a short-lived context on a worker.</summary>
public sealed class SqliteInventoryDataStore(IDbContextFactory<RistoManagerDbContext> contextFactory)
    : IInventoryDataStore
{
    public Task<IReadOnlyList<Ingredient>> GetIngredientsAsync(
        string? search,
        bool includeArchived,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<Ingredient>>(context =>
        {
            var query = context.Ingredients.AsNoTracking();
            if (!includeArchived)
            {
                query = query.Where(ingredient => !ingredient.IsArchived);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = CreateSearchPattern(search);
                query = query.Where(ingredient =>
                    EF.Functions.Like(ingredient.Name, pattern, "\\")
                    || (ingredient.Category != null && EF.Functions.Like(ingredient.Category, pattern, "\\")));
            }

            return query.OrderBy(ingredient => ingredient.Name).ToArray();
        }, cancellationToken);

    public Task<Ingredient?> GetIngredientAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExecuteAsync(context => context.Ingredients.AsNoTracking().SingleOrDefault(ingredient => ingredient.Id == id), cancellationToken);

    public Task<IReadOnlyList<Ingredient>> GetIngredientsByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<Ingredient>>(context => context.Ingredients.AsNoTracking()
            .Where(ingredient => ids.Contains(ingredient.Id))
            .ToArray(), cancellationToken);

    public Task<bool> IsIngredientReferencedAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            context => context.PurchaseItems.Any(item => item.IngredientId == id)
                || context.RecipeLines.Any(line => line.IngredientId == id),
            cancellationToken);

    public Task SaveIngredientAsync(Ingredient ingredient, bool isNew, CancellationToken cancellationToken = default) =>
        ExecuteAsync(context =>
        {
            if (isNew)
            {
                context.Ingredients.Add(ingredient);
            }
            else
            {
                context.Ingredients.Update(ingredient);
            }

            context.SaveChanges();
            return true;
        }, cancellationToken);

    public Task<IReadOnlyList<Supplier>> GetSuppliersAsync(
        string? search,
        bool includeArchived,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<Supplier>>(context =>
        {
            var query = context.Suppliers.AsNoTracking();
            if (!includeArchived)
            {
                query = query.Where(supplier => !supplier.IsArchived);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = CreateSearchPattern(search);
                query = query.Where(supplier =>
                    EF.Functions.Like(supplier.Name, pattern, "\\")
                    || (supplier.Email != null && EF.Functions.Like(supplier.Email, pattern, "\\"))
                    || (supplier.Phone != null && EF.Functions.Like(supplier.Phone, pattern, "\\")));
            }

            return query.OrderBy(supplier => supplier.Name).ToArray();
        }, cancellationToken);

    public Task<Supplier?> GetSupplierAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExecuteAsync(context => context.Suppliers.AsNoTracking().SingleOrDefault(supplier => supplier.Id == id), cancellationToken);

    public Task SaveSupplierAsync(Supplier supplier, bool isNew, CancellationToken cancellationToken = default) =>
        ExecuteAsync(context =>
        {
            if (isNew)
            {
                context.Suppliers.Add(supplier);
            }
            else
            {
                context.Suppliers.Update(supplier);
            }

            context.SaveChanges();
            return true;
        }, cancellationToken);

    public Task AddPurchaseAsync(Purchase purchase, CancellationToken cancellationToken = default) =>
        ExecuteAsync(context =>
        {
            context.Purchases.Add(purchase);
            context.SaveChanges();
            return true;
        }, cancellationToken);

    public Task<IReadOnlyList<PurchaseHistoryEntry>> GetPurchaseHistoryAsync(
        string? search,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<PurchaseHistoryEntry>>(context =>
        {
            var query = from item in context.PurchaseItems.AsNoTracking()
                        join purchase in context.Purchases.AsNoTracking() on item.PurchaseId equals purchase.Id
                        join supplier in context.Suppliers.AsNoTracking() on purchase.SupplierId equals supplier.Id
                        select new { Item = item, Purchase = purchase, Supplier = supplier };

            if (from is not null)
            {
                query = query.Where(row => row.Purchase.PurchaseDate >= from.Value);
            }

            if (to is not null)
            {
                query = query.Where(row => row.Purchase.PurchaseDate <= to.Value);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = CreateSearchPattern(search);
                query = query.Where(row =>
                    EF.Functions.Like(row.Supplier.Name, pattern, "\\")
                    || EF.Functions.Like(row.Item.IngredientNameAtPurchase, pattern, "\\")
                    || (row.Purchase.DocumentReference != null
                        && EF.Functions.Like(row.Purchase.DocumentReference, pattern, "\\")));
            }

            var rows = query
                .Select(row => new RawPurchaseHistoryEntry(
                    row.Purchase.Id,
                    row.Purchase.PurchaseDate,
                    row.Purchase.CreatedAtUtc,
                    row.Item.RecordedAtUtc,
                    row.Supplier.Name,
                    row.Purchase.DocumentReference,
                    row.Item.IngredientId,
                    row.Item.IngredientNameAtPurchase,
                    row.Item.LineNumber,
                    row.Item.PackageCount,
                    row.Item.PackageContentQuantity,
                    row.Item.PackageContentUnit,
                    row.Item.PricePerPackage,
                    row.Item.LineTotal))
                .ToArray();

            return OrderHistory(rows, cancellationToken);
        }, cancellationToken);

    public Task<IReadOnlyList<PurchaseHistoryEntry>> GetIngredientPriceHistoryAsync(
        Guid ingredientId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<PurchaseHistoryEntry>>(context =>
        {
            var rows = (from item in context.PurchaseItems.AsNoTracking()
                        join purchase in context.Purchases.AsNoTracking() on item.PurchaseId equals purchase.Id
                        join supplier in context.Suppliers.AsNoTracking() on purchase.SupplierId equals supplier.Id
                        where item.IngredientId == ingredientId
                        select new RawPurchaseHistoryEntry(
                            purchase.Id,
                            purchase.PurchaseDate,
                            purchase.CreatedAtUtc,
                            item.RecordedAtUtc,
                            supplier.Name,
                            purchase.DocumentReference,
                            item.IngredientId,
                            item.IngredientNameAtPurchase,
                            item.LineNumber,
                            item.PackageCount,
                            item.PackageContentQuantity,
                            item.PackageContentUnit,
                            item.PricePerPackage,
                            item.LineTotal))
                .ToArray();

            return OrderHistory(rows, cancellationToken);
        }, cancellationToken);

    private static PurchaseHistoryEntry[] OrderHistory(RawPurchaseHistoryEntry[] rows, CancellationToken token)
    {
        // SQLite cannot order DateTimeOffset. Sort the existing buffer without allocating four key arrays.
        token.ThrowIfCancellationRequested();
        Array.Sort(rows, static (a, b) =>
        {
            var comparison = b.PurchaseDate.CompareTo(a.PurchaseDate);
            if (comparison == 0) comparison = b.PurchaseCreatedAtUtc.CompareTo(a.PurchaseCreatedAtUtc);
            if (comparison == 0) comparison = b.RecordedAtUtc.CompareTo(a.RecordedAtUtc);
            if (comparison == 0) comparison = b.LineNumber.CompareTo(a.LineNumber);
            return comparison != 0 ? comparison : b.PurchaseId.CompareTo(a.PurchaseId);
        });
        token.ThrowIfCancellationRequested();
        return Array.ConvertAll(rows, ToPriceHistoryEntry);
    }

    private static PurchaseHistoryEntry ToPriceHistoryEntry(RawPurchaseHistoryEntry row)
    {
        var purchasedBaseQuantity = MeasurementUnitConverter.ToFamilyBase(
            row.PackageCount * row.PackageContentQuantity,
            row.PackageContentUnit);
        return new PurchaseHistoryEntry(
            row.PurchaseId,
            row.PurchaseDate,
            row.RecordedAtUtc,
            row.SupplierName,
            row.DocumentReference,
            row.IngredientId,
            row.IngredientNameAtPurchase,
            row.LineNumber,
            row.PackageCount,
            row.PackageContentQuantity,
            row.PackageContentUnit,
            row.PricePerPackage,
            row.LineTotal,
            row.LineTotal / purchasedBaseQuantity);
    }

    private static string CreateSearchPattern(string search)
    {
        var escaped = search.Trim()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }

    private Task<TResult> ExecuteAsync<TResult>(Func<RistoManagerDbContext, TResult> operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var context = contextFactory.CreateDbContext();
            return operation(context);
        }, cancellationToken);
    }

    private sealed record RawPurchaseHistoryEntry(
        Guid PurchaseId,
        DateOnly PurchaseDate,
        DateTimeOffset PurchaseCreatedAtUtc,
        DateTimeOffset RecordedAtUtc,
        string SupplierName,
        string? DocumentReference,
        Guid IngredientId,
        string IngredientNameAtPurchase,
        int LineNumber,
        decimal PackageCount,
        decimal PackageContentQuantity,
        MeasurementUnit PackageContentUnit,
        decimal PricePerPackage,
        decimal LineTotal);
}
