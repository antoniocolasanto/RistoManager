using RistoManager.Core.Domain;

namespace RistoManager.Application.Management;

public sealed record MenuScenario(decimal? Price = null, Guid? LineId = null, Guid? ReplacementId = null);

public sealed record MenuAnalysis(
    RecipeCostResult Current, RecipeCostResult PreviousPrices, RecipeCostResult? Simulation,
    IReadOnlyList<RecipeLine> Lines, int Servings)
{
    public decimal? CostChange => Current.CostPerServing - PreviousPrices.CostPerServing;
    public decimal? MarginChange => Simulation?.IngredientGrossMarginPerServing - Current.IngredientGrossMarginPerServing;
}

public sealed class MenuService(IMenuDataStore menu, IRecipeDataStore recipes, IInventoryDataStore inventory)
{
    public Task<IReadOnlyList<MenuDish>> ListAsync(bool includeArchived = false, CancellationToken token = default)
        => menu.ListAsync(includeArchived, token);

    public async Task<MenuDish> SaveAsync(MenuDish? original, string name, Guid recipeId, decimal price,
        CancellationToken token = default)
    {
        var recipe = await recipes.GetRecipeAsync(recipeId, token);
        if (recipe is null || recipe.IsArchived)
            throw new InvalidOperationException("Selezionare una ricetta attiva.");
        MenuDish dish;
        if (original is null)
            dish = MenuDish.Create(name, recipeId, price);
        else
        {
            dish = await ReloadAsync(original, token);
            dish.Edit(name, recipeId, price);
        }
        await menu.SaveAsync(dish, original?.Revision, token);
        return dish;
    }

    public async Task SetArchivedAsync(MenuDish original, bool archived, CancellationToken token = default)
    {
        var dish = await ReloadAsync(original, token);
        dish.SetArchived(archived);
        await menu.SaveAsync(dish, original.Revision, token);
    }

    private async Task<MenuDish> ReloadAsync(MenuDish original, CancellationToken token)
    {
        var dish = await menu.FindAsync(original.Id, token);
        if (dish is null || dish.Revision != original.Revision)
            throw new InvalidOperationException("Il piatto è cambiato. Ricaricare il menu.");
        return dish;
    }

    public async Task<MenuAnalysis> AnalyzeAsync(MenuDish original, DateOnly date, DateOnly referenceDate,
        MenuScenario? scenario = null, CancellationToken token = default)
    {
        if (referenceDate > date)
            throw new ArgumentException("La data di confronto deve precedere o coincidere con quella di analisi.");
        var dish = await ReloadAsync(original, token);
        var recipe = await recipes.GetRecipeAsync(dish.RecipeId, token)
            ?? throw new InvalidOperationException("Ricetta non trovata.");
        var version = recipe.VersionAt(date);

        Ingredient? replacement = null;
        var ids = version.Lines.Select(line => line.IngredientId).ToHashSet();
        if (scenario?.ReplacementId is Guid id)
        {
            replacement = await inventory.GetIngredientAsync(id, token)
                ?? throw new InvalidOperationException("Ingrediente sostitutivo non trovato.");
            ids.Add(id);
        }
        var prices = await recipes.GetLatestPurchasePricesAsOfAsync(ids, date, token);
        var earlier = referenceDate == date ? prices :
            await recipes.GetLatestPurchasePricesAsOfAsync(ids, referenceDate, token);

        // Only purchase prices change between columns, even across a recipe revision.
        var current = MenuCostCalculator.Calculate(version, date, prices, dish.Price);
        var previous = MenuCostCalculator.Calculate(version, referenceDate, earlier, dish.Price);
        var simulation = scenario is null ? null : MenuCostCalculator.Calculate(version, date, prices,
            scenario.Price ?? dish.Price, scenario.LineId, replacement);
        return new MenuAnalysis(current, previous, simulation,
            version.Lines.OrderBy(line => line.LineNumber).ToArray(), version.Servings);
    }
}
