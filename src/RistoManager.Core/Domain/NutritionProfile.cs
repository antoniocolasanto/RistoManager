using RistoManager.Core.Units;

namespace RistoManager.Core.Domain;

/// <summary>Optional nutrient values per explicitly stated quantity and measurement unit.</summary>
public sealed class NutritionProfile
{
    private NutritionProfile()
    {
    }

    private NutritionProfile(
        decimal basisQuantity,
        MeasurementUnit basisUnit,
        decimal? calories,
        decimal? proteinGrams,
        decimal? carbohydrateGrams,
        decimal? fatGrams)
    {
        BasisQuantity = basisQuantity;
        BasisUnit = basisUnit;
        Calories = calories;
        ProteinGrams = proteinGrams;
        CarbohydrateGrams = carbohydrateGrams;
        FatGrams = fatGrams;
    }

    public decimal BasisQuantity { get; private set; }
    public MeasurementUnit BasisUnit { get; private set; }
    public decimal? Calories { get; private set; }
    public decimal? ProteinGrams { get; private set; }
    public decimal? CarbohydrateGrams { get; private set; }
    public decimal? FatGrams { get; private set; }

    public static NutritionProfile? CreateOptional(
        decimal? basisQuantity,
        MeasurementUnit? basisUnit,
        decimal? calories,
        decimal? proteinGrams,
        decimal? carbohydrateGrams,
        decimal? fatGrams)
    {
        if (basisQuantity is null && basisUnit is null
            && calories is null && proteinGrams is null
            && carbohydrateGrams is null && fatGrams is null)
        {
            return null;
        }

        if (basisQuantity is null or <= 0 || basisUnit is null)
        {
            throw new ArgumentException("Specificare una quantità e un'unità per la base nutrizionale.");
        }

        if (calories is null && proteinGrams is null
            && carbohydrateGrams is null && fatGrams is null)
        {
            throw new ArgumentException("Inserire almeno un valore nutrizionale oppure lasciare vuota la scheda.");
        }

        ValidateNonNegative(calories, nameof(calories));
        ValidateNonNegative(proteinGrams, nameof(proteinGrams));
        ValidateNonNegative(carbohydrateGrams, nameof(carbohydrateGrams));
        ValidateNonNegative(fatGrams, nameof(fatGrams));
        MeasurementUnitConverter.GetFamily(basisUnit.Value);

        return new NutritionProfile(
            basisQuantity.Value,
            basisUnit.Value,
            calories,
            proteinGrams,
            carbohydrateGrams,
            fatGrams);
    }

    private static void ValidateNonNegative(decimal? value, string parameterName)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, value, "I valori nutrizionali non possono essere negativi.");
        }
    }
}
