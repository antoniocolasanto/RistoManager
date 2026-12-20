using RistoManager.Core.Domain;

namespace RistoManager.Application.Management;

/// <summary>Persistence boundary for versioned recipes and historical purchase pricing.</summary>
public interface IRecipeDataStore
{
    Task<IReadOnlyList<Recipe>> GetRecipesAsync(string? search, bool includeArchived, CancellationToken cancellationToken = default);
    Task<Recipe?> GetRecipeAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, decimal>> GetLatestPurchasePricesAsOfAsync(
        IReadOnlyCollection<Guid> ingredientIds,
        DateOnly costDate,
        CancellationToken cancellationToken = default);
    Task SaveRecipeAsync(Recipe recipe, bool isNew, RecipeVersion? newVersion, CancellationToken cancellationToken = default);
}
