using RistoManager.Core.Domain;
using RistoManager.Core.Units;

namespace RistoManager.UnitTests;

public sealed class MenuTests
{
    [Fact]
    public void DishValidatesBeforeChangingPriceAndRoundsOnlyToCents()
    {
        var id = Guid.NewGuid();
        var dish = MenuDish.Create("  Primo  ", id, 9.995m);
        Assert.Equal("Primo", dish.Name);
        Assert.Equal(10m, dish.Price);
        Assert.Throws<ArgumentOutOfRangeException>(() => dish.Edit("Altro", id, 0.004m));
        Assert.Throws<ArgumentException>(() => dish.Edit(" ", id, 5m));
        Assert.Throws<ArgumentException>(() => dish.Edit("Altro", Guid.Empty, 5m));
        Assert.Equal(1, dish.Revision);
        Assert.Equal(10m, dish.Price);
        dish.SetArchived(true);
        Assert.Throws<InvalidOperationException>(() => dish.Edit("Altro", id, 5m));
    }

    [Fact]
    public void ReplacementOnlyAffectsSelectedLineAndCanShowNegativeMargin()
    {
        var date = new DateOnly(2026, 1, 1);
        var draft = new RecipeLineDraft(Guid.NewGuid(), "Farina", MeasurementUnit.Gram, 100, MeasurementUnit.Gram, null);
        var version = Recipe.Create("Test", null).AddVersion(date, 1, 9m, [draft, draft]);
        var line = version.Lines.First();
        var other = Ingredient.Create("Semola", null, null, MeasurementUnit.Kilogram, null);
        var prices = new Dictionary<Guid, decimal> { [draft.IngredientId] = 0.01m, [other.Id] = 0.02m };
        var result = MenuCostCalculator.Calculate(version, date, prices, 2m, line.Id, other);
        Assert.Equal(3m, result.CostPerServing);
        Assert.Equal(-1m, result.IngredientGrossMarginPerServing);
        Assert.Equal(150m, result.FoodCostPercent);
        Assert.Equal(9m, version.SellingPricePerServing);
        Assert.All(version.Lines, item => Assert.Equal(draft.IngredientId, item.IngredientId));
        var water = Ingredient.Create("Acqua", null, null, MeasurementUnit.Liter, null);
        Assert.Throws<InvalidOperationException>(() => MenuCostCalculator.Calculate(version, date, prices, 2m, line.Id, water));
        Assert.Throws<InvalidOperationException>(() => MenuCostCalculator.Calculate(version, date, prices, 2m, Guid.NewGuid(), other));
        other.Archive();
        Assert.Throws<InvalidOperationException>(() => MenuCostCalculator.Calculate(version, date, prices, 2m, line.Id, other));
    }
}
