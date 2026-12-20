using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RistoManager.Application;
using RistoManager.Application.Management;
using RistoManager.Application.Persistence;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;
using RistoManager.Infrastructure;
using RistoManager.Infrastructure.Storage;

namespace RistoManager.IntegrationTests;

public sealed class InventoryAndRecipeTests
{
    [Fact]
    public async Task PurchaseHistory_PreservesEqualPriceEventsAndTheNameAtPurchaseTime()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var management = services.GetRequiredService<InventoryManagementService>();
        var ingredient = await management.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var supplier = await management.SaveSupplierAsync(NewSupplier("Molino Uno"));

        await management.CreatePurchaseAsync(Purchase(supplier.Id, new DateOnly(2026, 1, 3), ingredient.Id, 2m, 500m, 4.10m));
        await management.CreatePurchaseAsync(Purchase(supplier.Id, new DateOnly(2026, 1, 7), ingredient.Id, 2m, 500m, 4.10m));
        await management.CreatePurchaseAsync(Purchase(supplier.Id, new DateOnly(2026, 1, 9), ingredient.Id, 2m, 500m, 5.10m));
        await management.SaveIngredientAsync(NewIngredient("Farina rimacinata", MeasurementUnit.Gram, ingredient.Id));

        var history = await management.GetIngredientPriceHistoryAsync(ingredient.Id);

        Assert.Equal(3, history.Count);
        Assert.All(history, entry => Assert.Equal("Farina", entry.IngredientNameAtPurchase));
        Assert.Equal(0.0102m, history[0].PricePerFamilyBaseUnit);
        Assert.Equal(24.39m, history[0].PercentageChangeFromPrevious);
        Assert.Equal(0.0082m, history[1].PricePerFamilyBaseUnit);
        Assert.Equal(0m, history[1].PercentageChangeFromPrevious);
        Assert.Null(history[2].PercentageChangeFromPrevious);
    }

    [Fact]
    public async Task RecipeCost_UsesVersionAndLatestPurchaseAvailableOnDateWithoutFuturePrices()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var recipes = services.GetRequiredService<RecipeManagementService>();
        var ingredient = await inventory.SaveIngredientAsync(NewIngredient(
            "Pomodoro",
            MeasurementUnit.Gram,
            calories: 20m,
            nutritionBasisQuantity: 100m,
            nutritionBasisUnit: MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Orto"));
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, new DateOnly(2025, 1, 1), ingredient.Id, 1m, 1_000m, 2m));
        await recipes.SaveVersionAsync(NewRecipe(
            "Sugo",
            new DateOnly(2024, 1, 1),
            2,
            10m,
            new RecipeLineInput(ingredient.Id, 500m, MeasurementUnit.Gram)));
        var recipe = Assert.Single(await recipes.GetRecipesAsync());

        var beforePurchase = await recipes.CalculateCostAsync(recipe.Id, new DateOnly(2024, 12, 31), 25m);
        var firstVersionCost = await recipes.CalculateCostAsync(recipe.Id, new DateOnly(2025, 6, 30), 25m);
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, new DateOnly(2026, 1, 1), ingredient.Id, 1m, 1_000m, 20m));
        var samePastCostAfterFuturePurchase = await recipes.CalculateCostAsync(recipe.Id, new DateOnly(2025, 6, 30), 25m);

        Assert.Contains("Pomodoro", beforePurchase.MissingPriceIngredients);
        Assert.Null(beforePurchase.TotalRecipeCost);
        Assert.Equal(1.00m, firstVersionCost.TotalRecipeCost);
        Assert.Equal(0.50m, firstVersionCost.CostPerServing);
        Assert.Equal(5.00m, firstVersionCost.FoodCostPercent);
        Assert.Equal(9.50m, firstVersionCost.IngredientGrossMarginPerServing);
        Assert.Equal(2.00m, firstVersionCost.SuggestedSellingPricePerServing);
        Assert.Equal(firstVersionCost.TotalRecipeCost, samePastCostAfterFuturePurchase.TotalRecipeCost);
        Assert.Equal(50m, firstVersionCost.NutritionPerServing.Calories);

        await recipes.SaveVersionAsync(new RecipeInput(
            recipe.Id,
            "Sugo",
            null,
            new DateOnly(2025, 7, 1),
            2,
            10m,
            [new RecipeLineInput(ingredient.Id, 1_000m, MeasurementUnit.Gram)]));
        var priorVersion = await recipes.CalculateCostAsync(recipe.Id, new DateOnly(2025, 6, 30));
        var newVersion = await recipes.CalculateCostAsync(recipe.Id, new DateOnly(2025, 8, 1));
        var details = await recipes.GetRecipeDetailsAsync(recipe.Id);

        Assert.Equal(1, priorVersion.RecipeVersionNumber);
        Assert.Equal(2, newVersion.RecipeVersionNumber);
        Assert.Equal(2.00m, newVersion.TotalRecipeCost);
        Assert.Equal(2, details!.Versions.Count);
        Assert.Equal("Pomodoro", Assert.Single(details.CurrentLines).IngredientName);
    }

    [Fact]
    public async Task ArchivedRecordsRemainInHistoryAndReferencedIngredientFamilyCannotChange()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var recipes = services.GetRequiredService<RecipeManagementService>();
        var ingredient = await inventory.SaveIngredientAsync(NewIngredient("Olio", MeasurementUnit.Milliliter));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Frantoio"));
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, new DateOnly(2026, 1, 1), ingredient.Id, 1m, 1_000m, 5m, MeasurementUnit.Milliliter));
        await recipes.SaveVersionAsync(NewRecipe(
            "Condimento",
            new DateOnly(2026, 1, 1),
            1,
            null,
            new RecipeLineInput(ingredient.Id, 10m, MeasurementUnit.Milliliter)));

        await inventory.ArchiveIngredientAsync(ingredient.Id);
        await inventory.ArchiveSupplierAsync(supplier.Id);
        var history = await inventory.GetIngredientPriceHistoryAsync(ingredient.Id);
        var changedFamily = NewIngredient("Olio", MeasurementUnit.Gram, ingredient.Id);

        Assert.Single(history);
        await Assert.ThrowsAsync<InvalidOperationException>(() => inventory.SaveIngredientAsync(changedFamily));
        await Assert.ThrowsAsync<InvalidOperationException>(() => inventory.CreatePurchaseAsync(
            Purchase(supplier.Id, new DateOnly(2026, 1, 2), ingredient.Id, 1m, 1m, 1m, MeasurementUnit.Milliliter)));

        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>().CreateDbContext();
        var foreignKeyException = Assert.Throws<SqliteException>(() => context.Ingredients
            .Where(item => item.Id == ingredient.Id)
            .ExecuteDelete());
        Assert.Equal(19, foreignKeyException.SqliteErrorCode);
    }

    [Fact]
    public async Task VersionSnapshotsNutritionAndSQLiteMigrationTablesArePersisted()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var management = services.GetRequiredService<InventoryManagementService>();
        var recipes = services.GetRequiredService<RecipeManagementService>();
        var ingredient = await management.SaveIngredientAsync(NewIngredient(
            "Zucchero", MeasurementUnit.Gram, calories: 400m, nutritionBasisQuantity: 100m, nutritionBasisUnit: MeasurementUnit.Gram));
        var supplier = await management.SaveSupplierAsync(NewSupplier("Dispensa"));
        await management.CreatePurchaseAsync(Purchase(supplier.Id, new DateOnly(2026, 1, 1), ingredient.Id, 1m, 1_000m, 3m));
        await recipes.SaveVersionAsync(NewRecipe(
            "Crema",
            new DateOnly(2026, 1, 1),
            2,
            null,
            new RecipeLineInput(ingredient.Id, 100m, MeasurementUnit.Gram)));
        var recipe = Assert.Single(await recipes.GetRecipesAsync());
        var result = await recipes.CalculateCostAsync(recipe.Id, new DateOnly(2026, 1, 2));

        Assert.Equal(0.30m, result.TotalRecipeCost);
        Assert.Equal(400m, result.NutritionPerRecipe.Calories);
        Assert.Equal(200m, result.NutritionPerServing.Calories);
        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>().CreateDbContext();
        Assert.Equal(3, context.Database.GetAppliedMigrations().Count());
        Assert.Equal(1, context.Recipes.Count());
        Assert.Equal(1, context.RecipeVersions.Count());
        Assert.Equal(1, context.RecipeLines.Count());
    }

    private static IngredientInput NewIngredient(
        string name,
        MeasurementUnit unit,
        Guid? id = null,
        decimal? calories = null,
        decimal? nutritionBasisQuantity = null,
        MeasurementUnit? nutritionBasisUnit = null) =>
        new(id, name, "Test", null, unit, nutritionBasisQuantity, nutritionBasisUnit, calories, null, null, null);

    private static SupplierInput NewSupplier(string name) => new(null, name, null, null, null, null, null);

    private static PurchaseInput Purchase(
        Guid supplierId,
        DateOnly date,
        Guid ingredientId,
        decimal packages,
        decimal content,
        decimal price,
        MeasurementUnit unit = MeasurementUnit.Gram) =>
        new(supplierId, date, null, null,
            [new PurchaseLineInput(ingredientId, packages, content, unit, price)]);

    private static RecipeInput NewRecipe(
        string name,
        DateOnly effectiveFrom,
        int servings,
        decimal? sellingPrice,
        RecipeLineInput line) =>
        new(null, name, null, effectiveFrom, servings, sellingPrice, [line]);

    private static async Task<ServiceProvider> CreateServicesAsync(SqliteDatabaseOptions options)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.ClearProviders());
        services.AddApplication();
        services.AddInfrastructure(options);
        var provider = services.BuildServiceProvider(validateScopes: true);
        await provider.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
        return provider;
    }

    private sealed class TemporaryStore : IDisposable
    {
        public TemporaryStore()
        {
            RootDirectory = Path.Combine(Path.GetTempPath(), $"RistoManager-Inventory-{Guid.NewGuid():N}");
            Options = new SqliteDatabaseOptions(new AppDataPaths(RootDirectory), 5);
        }

        public string RootDirectory { get; }
        public SqliteDatabaseOptions Options { get; }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
    }
}
