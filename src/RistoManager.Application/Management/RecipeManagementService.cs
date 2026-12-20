using RistoManager.Core.Domain;

namespace RistoManager.Application.Management;

/// <summary>Coordinates recipe versioning and deterministic costs using purchase prices available on the requested date.</summary>
public sealed class RecipeManagementService(IRecipeDataStore store, IInventoryDataStore inventory)
{
    public async Task<IReadOnlyList<RecipeListEntry>> GetRecipesAsync(
        string? search = null,
        bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        var recipes = await store.GetRecipesAsync(search, includeArchived, cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return recipes.Select(recipe =>
        {
            var current = recipe.Versions
                .Where(version => version.EffectiveFrom <= today)
                .OrderByDescending(version => version.EffectiveFrom)
                .ThenByDescending(version => version.VersionNumber)
                .FirstOrDefault();
            return new RecipeListEntry(
                recipe.Id,
                recipe.Name,
                recipe.Description,
                recipe.IsArchived,
                current?.VersionNumber,
                current?.EffectiveFrom,
                current?.Servings,
                current?.SellingPricePerServing);
        }).ToArray();
    }

    public async Task<RecipeDetails?> GetRecipeDetailsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var recipe = await store.GetRecipeAsync(id, cancellationToken);
        if (recipe is null)
        {
            return null;
        }

        var versions = recipe.Versions
            .OrderByDescending(version => version.VersionNumber)
            .ToArray();
        var current = versions.FirstOrDefault();
        return new RecipeDetails(
            recipe.Id,
            recipe.Name,
            recipe.Description,
            recipe.IsArchived,
            versions.Select(version => new RecipeVersionEntry(
                version.Id,
                version.VersionNumber,
                version.EffectiveFrom,
                version.Servings,
                version.SellingPricePerServing,
                version.Lines.Count)).ToArray(),
            current?.Lines.OrderBy(line => line.LineNumber)
                .Select(line => new RecipeLineEntry(line.IngredientId, line.IngredientNameAtVersion, line.Quantity, line.Unit))
                .ToArray() ?? []);
    }

    public async Task<Guid> SaveVersionAsync(RecipeInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Lines);

        var isNew = input.Id is null;
        var recipe = isNew
            ? Recipe.Create(input.Name, input.Description)
            : await store.GetRecipeAsync(input.Id!.Value, cancellationToken)
                ?? throw new InvalidOperationException("La ricetta selezionata non esiste più.");
        if (!isNew && recipe.IsArchived)
        {
            throw new InvalidOperationException("Ripristinare la ricetta prima di crearne una nuova versione.");
        }

        recipe.UpdateDetails(input.Name, input.Description);
        var ingredientIds = input.Lines.Select(line => line.IngredientId).Distinct().ToArray();
        var ingredients = (await inventory.GetIngredientsByIdsAsync(ingredientIds, cancellationToken))
            .ToDictionary(ingredient => ingredient.Id);
        var drafts = new List<RecipeLineDraft>(input.Lines.Count);
        foreach (var line in input.Lines)
        {
            if (line.Quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(input), "Le quantità della ricetta devono essere positive.");
            }

            if (!ingredients.TryGetValue(line.IngredientId, out var ingredient))
            {
                throw new InvalidOperationException("Una riga della ricetta fa riferimento a un ingrediente non più disponibile.");
            }

            if (ingredient.IsArchived)
            {
                throw new InvalidOperationException($"L'ingrediente '{ingredient.Name}' è archiviato e non può essere inserito in una nuova ricetta.");
            }

            drafts.Add(new RecipeLineDraft(
                ingredient.Id,
                ingredient.Name,
                ingredient.BaseUnit,
                line.Quantity,
                line.Unit,
                CopyNutrition(ingredient.Nutrition)));
        }

        var version = recipe.AddVersion(
            input.EffectiveFrom,
            input.Servings,
            input.SellingPricePerServing,
            drafts);
        await store.SaveRecipeAsync(recipe, isNew, version, cancellationToken);
        return recipe.Id;
    }

    public async Task ArchiveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var recipe = await store.GetRecipeAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("La ricetta selezionata non esiste più.");
        recipe.Archive();
        await store.SaveRecipeAsync(recipe, isNew: false, newVersion: null, cancellationToken);
    }

    public async Task RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var recipe = await store.GetRecipeAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("La ricetta selezionata non esiste più.");
        recipe.Restore();
        await store.SaveRecipeAsync(recipe, isNew: false, newVersion: null, cancellationToken);
    }

    public async Task<RecipeCostResult> CalculateCostAsync(
        Guid recipeId,
        DateOnly costDate,
        decimal? targetFoodCostPercent = null,
        CancellationToken cancellationToken = default)
    {
        var recipe = await store.GetRecipeAsync(recipeId, cancellationToken)
            ?? throw new InvalidOperationException("La ricetta selezionata non esiste più.");
        var version = recipe.Versions
            .Where(candidate => candidate.EffectiveFrom <= costDate)
            .OrderByDescending(candidate => candidate.EffectiveFrom)
            .ThenByDescending(candidate => candidate.VersionNumber)
            .FirstOrDefault()
            ?? throw new InvalidOperationException("Alla data selezionata non esiste ancora una versione della ricetta.");
        var ingredientIds = version.Lines.Select(line => line.IngredientId).Distinct().ToArray();
        var prices = await store.GetLatestPurchasePricesAsOfAsync(ingredientIds, costDate, cancellationToken);
        return RecipeCostCalculator.Calculate(version, costDate, prices, targetFoodCostPercent);
    }

    private static NutritionProfile? CopyNutrition(NutritionProfile? profile) => profile is null
        ? null
        : NutritionProfile.CreateOptional(
            profile.BasisQuantity,
            profile.BasisUnit,
            profile.Calories,
            profile.ProteinGrams,
            profile.CarbohydrateGrams,
            profile.FatGrams);
}
