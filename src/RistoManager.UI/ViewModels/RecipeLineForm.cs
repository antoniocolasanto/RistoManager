using RistoManager.Core.Units;

namespace RistoManager.UI.ViewModels;

public sealed record RecipeLineForm(Guid IngredientId, string IngredientName, decimal Quantity, MeasurementUnit Unit);
