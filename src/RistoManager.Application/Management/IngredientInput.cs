using RistoManager.Core.Units;

namespace RistoManager.Application.Management;

public sealed record IngredientInput(
    Guid? Id,
    string Name,
    string? Category,
    string? Description,
    MeasurementUnit BaseUnit,
    decimal? NutritionBasisQuantity,
    MeasurementUnit? NutritionBasisUnit,
    decimal? CaloriesPerBasis,
    decimal? ProteinGramsPerBasis,
    decimal? CarbohydrateGramsPerBasis,
    decimal? FatGramsPerBasis);
