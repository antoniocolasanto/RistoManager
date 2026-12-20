using RistoManager.Core.Financial;
using RistoManager.Core.Units;

namespace RistoManager.Core.Domain;

/// <summary>Deterministic recipe calculations. Prices are expressed per family base unit.</summary>
public static class RecipeCostCalculator
{
    public static RecipeCostResult Calculate(
        RecipeVersion version,
        DateOnly costDate,
        IReadOnlyDictionary<Guid, decimal> pricePerFamilyBaseUnit,
        decimal? targetFoodCostPercent = null)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(pricePerFamilyBaseUnit);

        if (targetFoodCostPercent is <= 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetFoodCostPercent),
                "Il food cost obiettivo deve essere maggiore di 0 e non superiore a 100%.");
        }

        if (pricePerFamilyBaseUnit.Any(pair => pair.Value < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(pricePerFamilyBaseUnit), "I prezzi per unità base non possono essere negativi.");
        }

        var missingPrices = version.Lines
            .Where(line => !pricePerFamilyBaseUnit.ContainsKey(line.IngredientId))
            .Select(line => line.IngredientNameAtVersion)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        decimal? totalCost = null;
        decimal? costPerServing = null;
        decimal? foodCost = null;
        decimal? margin = null;
        decimal? suggestedPrice = null;

        if (missingPrices.Length == 0)
        {
            var rawCost = version.Lines.Sum(line =>
                MeasurementUnitConverter.ToFamilyBase(line.Quantity, line.Unit)
                * pricePerFamilyBaseUnit[line.IngredientId]);

            totalCost = FinancialPrecision.RoundRecipeCost(rawCost);
            costPerServing = FinancialPrecision.RoundRecipeCost(rawCost / version.Servings);

            if (version.SellingPricePerServing is decimal sellingPrice)
            {
                foodCost = FinancialPrecision.RoundPercentage(costPerServing.Value / sellingPrice * 100m);
                margin = FinancialPrecision.RoundRecipeCost(sellingPrice - costPerServing.Value);
            }

            if (targetFoodCostPercent is decimal target)
            {
                suggestedPrice = FinancialPrecision.RoundSuggestedPriceUp(costPerServing.Value * 100m / target);
            }
        }

        var nutrition = CalculateNutrition(version);
        return new RecipeCostResult(
            version.VersionNumber,
            costDate,
            totalCost,
            costPerServing,
            version.SellingPricePerServing,
            foodCost,
            margin,
            suggestedPrice,
            missingPrices,
            nutrition,
            DivideNutrition(nutrition, version.Servings));
    }

    private static RecipeNutritionValues CalculateNutrition(RecipeVersion version) => new(
        SumNutrient(version, profile => profile.Calories),
        SumNutrient(version, profile => profile.ProteinGrams),
        SumNutrient(version, profile => profile.CarbohydrateGrams),
        SumNutrient(version, profile => profile.FatGrams));

    private static decimal? SumNutrient(
        RecipeVersion version,
        Func<NutritionProfile, decimal?> selectValue)
    {
        decimal total = 0;
        foreach (var line in version.Lines)
        {
            if (line.NutritionSnapshot is not { } profile || selectValue(profile) is not decimal value)
            {
                return null;
            }

            var amountInBasisUnit = MeasurementUnitConverter.Convert(
                line.Quantity,
                line.Unit,
                profile.BasisUnit);
            total += amountInBasisUnit / profile.BasisQuantity * value;
        }

        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    private static RecipeNutritionValues DivideNutrition(RecipeNutritionValues total, int servings) => new(
        Divide(total.Calories, servings),
        Divide(total.ProteinGrams, servings),
        Divide(total.CarbohydrateGrams, servings),
        Divide(total.FatGrams, servings));

    private static decimal? Divide(decimal? value, int divisor) => value is null
        ? null
        : Math.Round(value.Value / divisor, 2, MidpointRounding.AwayFromZero);
}
