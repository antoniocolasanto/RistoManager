using RistoManager.Core.Domain;

namespace RistoManager.Application.Management;

/// <summary>Persistence boundary for inventory, suppliers and purchase history.</summary>
public interface IInventoryDataStore
{
    Task<IReadOnlyList<Ingredient>> GetIngredientsAsync(string? search, bool includeArchived, CancellationToken cancellationToken = default);
    Task<Ingredient?> GetIngredientAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Ingredient>> GetIngredientsByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);
    Task<bool> IsIngredientReferencedAsync(Guid id, CancellationToken cancellationToken = default);
    Task SaveIngredientAsync(Ingredient ingredient, bool isNew, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Supplier>> GetSuppliersAsync(string? search, bool includeArchived, CancellationToken cancellationToken = default);
    Task<Supplier?> GetSupplierAsync(Guid id, CancellationToken cancellationToken = default);
    Task SaveSupplierAsync(Supplier supplier, bool isNew, CancellationToken cancellationToken = default);

    Task AddPurchaseAsync(Purchase purchase, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PurchaseHistoryEntry>> GetPurchaseHistoryAsync(string? search, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PurchaseHistoryEntry>> GetIngredientPriceHistoryAsync(Guid ingredientId, CancellationToken cancellationToken = default);
}
