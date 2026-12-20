using RistoManager.Core.Units;

namespace RistoManager.Core.Domain;

public sealed record RecipeLineDraft(
    Guid IngredientId,
    string IngredientName,
    MeasurementUnit IngredientBaseUnit,
    decimal Quantity,
    MeasurementUnit Unit,
    NutritionProfile? NutritionSnapshot);
