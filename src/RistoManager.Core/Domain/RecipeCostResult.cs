namespace RistoManager.Core.Domain;

public sealed record RecipeCostResult(
    int RecipeVersionNumber,
    DateOnly CostDate,
    decimal? TotalRecipeCost,
    decimal? CostPerServing,
    decimal? SellingPricePerServing,
    decimal? FoodCostPercent,
    decimal? IngredientGrossMarginPerServing,
    decimal? SuggestedSellingPricePerServing,
    IReadOnlyList<string> MissingPriceIngredients,
    RecipeNutritionValues NutritionPerRecipe,
    RecipeNutritionValues NutritionPerServing);
