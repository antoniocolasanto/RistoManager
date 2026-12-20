using RistoManager.Core.Domain;
using RistoManager.Core.Financial;
using RistoManager.Core.Units;

namespace RistoManager.UnitTests;

public sealed class DomainCalculationTests
{
    [Theory]
    [InlineData(1.25, MeasurementUnit.Kilogram, MeasurementUnit.Gram, 1250)]
    [InlineData(2500, MeasurementUnit.Milligram, MeasurementUnit.Gram, 2.5)]
    [InlineData(1.5, MeasurementUnit.Liter, MeasurementUnit.Milliliter, 1500)]
    [InlineData(12, MeasurementUnit.Unit, MeasurementUnit.Piece, 12)]
    public void MeasurementConversion_ConvertsWithinTheSameFamily(
        decimal quantity,
        MeasurementUnit from,
        MeasurementUnit to,
        decimal expected)
    {
        Assert.Equal(expected, MeasurementUnitConverter.Convert(quantity, from, to));
    }

    [Fact]
    public void MeasurementConversion_RejectsMassToVolumeWithoutDensity()
    {
        Assert.Throws<InvalidOperationException>(
            () => MeasurementUnitConverter.Convert(1m, MeasurementUnit.Kilogram, MeasurementUnit.Liter));
    }

    [Fact]
    public void PurchaseCostPrecision_UsesExplicitMidpointRules()
    {
        Assert.Equal(1.2346m, FinancialPrecision.RoundPackagePrice(1.23455m));
        Assert.Equal(1.01m, FinancialPrecision.RoundCurrency(1.005m));
        Assert.Equal(2.09m, FinancialPrecision.RoundSuggestedPriceUp(2.081m));
    }

    [Fact]
    public void RecipeCostCalculator_ComputesCostFoodCostMarginAndNutritionDeterministically()
    {
        var nutrition = NutritionProfile.CreateOptional(
            basisQuantity: 100m,
            basisUnit: MeasurementUnit.Gram,
            calories: 360m,
            proteinGrams: 12m,
            carbohydrateGrams: 72m,
            fatGrams: 2m);
        var recipe = Recipe.Create("Pasta", null);
        var version = recipe.AddVersion(
            new DateOnly(2026, 12, 1),
            servings: 2,
            sellingPricePerServing: 10m,
            [new RecipeLineDraft(
                Guid.NewGuid(),
                "Pasta secca",
                MeasurementUnit.Kilogram,
                250m,
                MeasurementUnit.Gram,
                nutrition)]);

        var result = RecipeCostCalculator.Calculate(
            version,
            new DateOnly(2026, 12, 1),
            new Dictionary<Guid, decimal> { [version.Lines.Single().IngredientId] = 0.005m },
            targetFoodCostPercent: 30m);

        Assert.Equal(1.25m, result.TotalRecipeCost);
        Assert.Equal(0.625m, result.CostPerServing);
        Assert.Equal(6.25m, result.FoodCostPercent);
        Assert.Equal(9.375m, result.IngredientGrossMarginPerServing);
        Assert.Equal(2.09m, result.SuggestedSellingPricePerServing);
        Assert.Equal(900m, result.NutritionPerRecipe.Calories);
        Assert.Equal(30m, result.NutritionPerRecipe.ProteinGrams);
        Assert.Equal(450m, result.NutritionPerServing.Calories);
        Assert.Empty(result.MissingPriceIngredients);
    }

    [Fact]
    public void RecipeCostCalculator_LeavesCostUndeterminedWhenHistoricalPriceIsMissing()
    {
        var recipe = Recipe.Create("Pasta", null);
        var version = recipe.AddVersion(
            new DateOnly(2026, 12, 1),
            1,
            null,
            [new RecipeLineDraft(
                Guid.NewGuid(),
                "Pasta secca",
                MeasurementUnit.Kilogram,
                100m,
                MeasurementUnit.Gram,
                null)]);

        var result = RecipeCostCalculator.Calculate(
            version,
            new DateOnly(2026, 12, 1),
            new Dictionary<Guid, decimal>());

        Assert.Null(result.TotalRecipeCost);
        Assert.Null(result.CostPerServing);
        Assert.Single(result.MissingPriceIngredients);
        Assert.Equal("Pasta secca", result.MissingPriceIngredients[0]);
    }

    [Fact]
    public void Recipe_AddVersionRequiresNonDecreasingEffectiveDates()
    {
        var recipe = Recipe.Create("Pasta", null);
        recipe.AddVersion(
            new DateOnly(2026, 12, 2),
            1,
            null,
            [new RecipeLineDraft(Guid.NewGuid(), "A", MeasurementUnit.Gram, 1m, MeasurementUnit.Gram, null)]);

        Assert.Throws<InvalidOperationException>(() => recipe.AddVersion(
            new DateOnly(2026, 12, 1),
            1,
            null,
            [new RecipeLineDraft(Guid.NewGuid(), "A", MeasurementUnit.Gram, 1m, MeasurementUnit.Gram, null)]));
    }
}
