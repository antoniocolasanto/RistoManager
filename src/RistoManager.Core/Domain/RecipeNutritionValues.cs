namespace RistoManager.Core.Domain;

public sealed record RecipeNutritionValues(
    decimal? Calories,
    decimal? ProteinGrams,
    decimal? CarbohydrateGrams,
    decimal? FatGrams);
