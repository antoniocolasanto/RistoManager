using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
        Assert.Equal(6, context.Database.GetAppliedMigrations().Count());
        Assert.Equal(1, context.Recipes.Count());
        Assert.Equal(1, context.RecipeVersions.Count());
        Assert.Equal(1, context.RecipeLines.Count());
    }

    [Fact]
    public async Task MenuMigrationPreservesPhaseFiveRecipeAndBacksUpBeforeCreatingTable()
    {
        using var store = new TemporaryStore();
        store.Options.Paths.EnsureDataDirectory();
        using var services = new ServiceCollection().AddLogging().AddApplication()
            .AddInfrastructure(store.Options).BuildServiceProvider();
        var factory = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>();
        using (var context = factory.CreateDbContext())
            await context.GetService<IMigrator>().MigrateAsync("20261207184959_Phase5RecipesFoodCost");

        var inventory = services.GetRequiredService<InventoryManagementService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var recipes = services.GetRequiredService<RecipeManagementService>();
        var id = await recipes.SaveVersionAsync(NewRecipe("Pane", new DateOnly(2026, 1, 1), 2, null,
            new RecipeLineInput(flour.Id, 400m, MeasurementUnit.Gram)));
        var initializer = services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync();
        await initializer.InitializeAsync();
        using var db = factory.CreateDbContext();
        Assert.Empty(db.MenuDishes);
        Assert.Equal(id, db.Recipes.Single().Id);
        Assert.Equal(flour.Id, db.RecipeLines.Single().IngredientId);
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(store.Options.Paths.DataDirectory, "Backups"),
            "*beforemigration*.db"));
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = backup, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var query = connection.CreateCommand();
        query.CommandText = "SELECT count(*) FROM Recipes";
        Assert.Equal(1L, query.ExecuteScalar());
        query.CommandText = "SELECT count(*) FROM sqlite_master WHERE name='MenuDishes'";
        Assert.Equal(0L, query.ExecuteScalar());
    }

    [Fact]
    public async Task MenuSurvivesReopeningAndRejectsStaleEditsAndArchivedRecipes()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var recipes = services.GetRequiredService<RecipeManagementService>();
        var menu = services.GetRequiredService<MenuService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var id = await recipes.SaveVersionAsync(NewRecipe("Base", new DateOnly(2026, 1, 1), 2, null,
            new RecipeLineInput(flour.Id, 400m, MeasurementUnit.Gram)));
        var dish = await menu.SaveAsync(null, "Pizza", id, 11m);
        var updated = await menu.SaveAsync(dish, "Pizza rossa", id, 12.345m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => menu.SaveAsync(dish, "Vecchio", id, 10m));
        await menu.SetArchivedAsync(updated, true);
        Assert.Empty(await menu.ListAsync());
        using var reopened = await CreateServicesAsync(store.Options);
        var other = reopened.GetRequiredService<MenuService>();
        var archived = Assert.Single(await other.ListAsync(true));
        Assert.True(archived.IsArchived);
        Assert.Equal("Pizza rossa", archived.Name);
        Assert.Equal(12.35m, archived.Price);
        await other.SetArchivedAsync(archived, false);
        Assert.Equal(dish.Id, Assert.Single(await menu.ListAsync()).Id);
        await recipes.ArchiveAsync(id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => menu.SaveAsync(null, "Altra", id, 3m));
    }

    [Fact]
    public async Task MenuIsolatesPriceChangesAndNeverWritesScenarios()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var recipes = services.GetRequiredService<RecipeManagementService>();
        var menu = services.GetRequiredService<MenuService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var alternative = await inventory.SaveIngredientAsync(NewIngredient("Semola", MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Mulino"));
        var first = new DateOnly(2026, 1, 1);
        var second = first.AddDays(1);
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, first, flour.Id, 1, 1000, 2));
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, second, flour.Id, 1, 1000, 3));
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, second.AddDays(1), flour.Id, 1, 1000, 99));
        var input = NewRecipe("Pane", first, 1, 8m, new RecipeLineInput(flour.Id, 400, MeasurementUnit.Gram));
        var id = await recipes.SaveVersionAsync(input);
        await recipes.SaveVersionAsync(input with { Id = id, EffectiveFrom = second, Servings = 2 });
        var dish = await menu.SaveAsync(null, "Porzione", id, 5m);
        var result = await menu.AnalyzeAsync(dish, second, first, new MenuScenario(6m));
        Assert.Equal(0.40m, result.PreviousPrices.CostPerServing);
        Assert.Equal(0.60m, result.Current.CostPerServing);
        Assert.Equal(0.20m, result.CostChange);
        Assert.Equal(12m, result.Current.FoodCostPercent);
        Assert.Equal(10m, result.Simulation!.FoodCostPercent);
        Assert.Equal(1m, result.MarginChange);
        var change = new MenuScenario(4m, Assert.Single(result.Lines).Id, alternative.Id);
        var missing = await menu.AnalyzeAsync(dish, second, first.AddDays(-1), change);
        Assert.Null(missing.CostChange);
        Assert.Null(missing.Simulation!.CostPerServing);
        Assert.Equal("Semola", Assert.Single(missing.Simulation.MissingPriceIngredients));
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, second, alternative.Id, 1, 1000, 1));
        var simulated = await menu.AnalyzeAsync(dish, second, first, change);
        Assert.Equal(0.20m, simulated.Simulation!.CostPerServing);
        Assert.Equal(3.80m, simulated.Simulation.IngredientGrossMarginPerServing);
        Assert.Equal(5m, Assert.Single(await menu.ListAsync()).Price);
        var details = await recipes.GetRecipeDetailsAsync(id);
        Assert.Equal(2, details!.Versions.Count);
        Assert.Equal(flour.Id, Assert.Single(details.CurrentLines).IngredientId);
        Assert.Equal(8m, (await recipes.CalculateCostAsync(id, second)).SellingPricePerServing);
        await Assert.ThrowsAsync<ArgumentException>(() => menu.AnalyzeAsync(dish, first, second));
        await Assert.ThrowsAsync<InvalidOperationException>(() => menu.AnalyzeAsync(dish, first, first, change));
    }

    [Fact]
    public async Task InvoiceRequiresReviewAndDoesNotDuplicatePurchases()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var invoices = services.GetRequiredService<InvoiceService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Mulino"));
        var other = await inventory.SaveSupplierAsync(NewSupplier("Altro"));
        var date = new DateOnly(2026, 12, 1);
        var order = await inventory.CreatePurchaseAsync(Purchase(supplier.Id, date, flour.Id, 1, 1000, 3));
        Assert.Equal(3m, Assert.Single(await invoices.AvailableAsync(supplier.Id)).Total);
        Invoice Make(Guid id, string number) => Invoice.Create(id, number, date, null, 3m, 0.30m, 3.30m, [], [order.Id]);
        var invoice = Make(supplier.Id, "A/12");
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmAsync(invoice, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmAsync(Make(other.Id, "A/12"), true));
        Assert.Empty(await invoices.SearchAsync());
        await invoices.ConfirmAsync(invoice, true);
        Assert.Empty(await invoices.AvailableAsync(supplier.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmAsync(Make(supplier.Id, "B/12"), true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmAsync(
            Invoice.Create(supplier.Id, " a/12 ", date, null, null, null, 3m, [], []), true));
        Assert.Single(await invoices.SearchAsync("mulino"));
        Assert.Equal(order.Id, Assert.Single((await invoices.GetAsync(invoice.Id)).Purchases).PurchaseId);
        Assert.Equal(order.Id, Assert.Single(await invoices.LinkedAsync(invoice)).Id);
        Assert.Single(await inventory.GetPurchaseHistoryAsync());
    }

    [Fact]
    public async Task InvoiceBackupRestoresAttachmentAndReviewedRows()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var supplier = await services.GetRequiredService<InventoryManagementService>().SaveSupplierAsync(NewSupplier("Test"));
        var invoices = services.GetRequiredService<InvoiceService>();
        var backup = services.GetRequiredService<IDatabaseBackupService>();
        var fields = new InvoiceFields("Test", "01", "23/12/2026", "IT12345678901", "10", "1", "11",
            [new InvoiceRow { Description = "Pane", Quantity = "2", Unit = "kg", UnitPrice = "5,0000", Amount = "10", VatRate = "10" }]);
        var original = new InvoiceImport("Test.pdf", "%PDF-1.4"u8.ToArray(), "testo", "", fields);
        var invoice = InvoiceReview.Prepare(supplier.Id, fields, [], original);
        await invoices.ConfirmAsync(invoice, true);
        var copy = await backup.CreateManualBackupAsync();
        await invoices.ConfirmAsync(InvoiceReview.Prepare(supplier.Id, fields with { Number = "02" }, []), true);
        await backup.RestoreBackupAsync(copy.FilePath);
        Assert.Single(await invoices.SearchAsync());
        var restored = await invoices.GetAsync(invoice.Id);
        Assert.Equal(original.Bytes, restored.Original);
        Assert.Equal("testo", restored.SourceText);
        Assert.Equal(5m, Assert.Single(restored.Lines).UnitPrice);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AssistedPurchaseFeedsHistoryAndRecipesOnce(bool archived)
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var invoices = services.GetRequiredService<InvoiceService>();
        var recipes = services.GetRequiredService<RecipeManagementService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Mulino"));
        var date = new DateOnly(2026, 12, 23);
        var line = new InvoiceLine("Farina", 2, "kg", 5, 10, 10);
        var bill = Invoice.Create(supplier.Id, "A/123", date, null, 25, 2.50m, 27.50m,
            [line, new InvoiceLine("Trasporto", 1, null, 5, 5, 10), line], [], "original.pdf", [1, 2, 3]);
        if (archived) await invoices.ConfirmAsync(bill, true);
        var row = new MappedInvoiceLine(1, flour.Id, 2, 1, MeasurementUnit.Kilogram, 5);
        var plan = new InvoicePurchasePlan(date.AddDays(-1), [row, row with { Position = 3 }]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmPurchaseAsync(bill, archived, plan, false));
        Assert.Empty(await inventory.GetPurchaseHistoryAsync());
        Assert.Equal(archived ? 1 : 0, (await invoices.SearchAsync()).Count);
        var purchase = await invoices.ConfirmPurchaseAsync(bill, archived, plan, true);
        Assert.Equal(20m, purchase.Total);
        Assert.Equal("A/123", purchase.DocumentReference);
        Assert.Equal(plan.Date, purchase.PurchaseDate);
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmPurchaseAsync(bill, true, plan, true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmPurchaseAsync(bill, false, plan, true));
        var saved = await invoices.GetAsync(bill.Id);
        Assert.Equal(purchase.Id, Assert.Single(saved.Purchases).PurchaseId);
        Assert.Equal(3, saved.Lines.Count);
        Assert.Equal(bill.Original, saved.Original);
        Assert.Equal(2, (await inventory.GetPurchaseHistoryAsync()).Count);
        var id = await recipes.SaveVersionAsync(NewRecipe("Pane", date.AddDays(-2), 1, 5,
            new RecipeLineInput(flour.Id, 400, MeasurementUnit.Gram)));
        Assert.Null((await recipes.CalculateCostAsync(id, date.AddDays(-2))).CostPerServing);
        Assert.Equal(2m, (await recipes.CalculateCostAsync(id, plan.Date)).CostPerServing);
    }

    [Fact]
    public async Task AssistedPurchaseRollsBackOnLinkFailureAndChecksManualReferences()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var invoices = services.GetRequiredService<InvoiceService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Mulino"));
        var date = new DateOnly(2026, 12, 23);
        var bill = Invoice.Create(supplier.Id, "A/123", date, null, 10, 1, 11,
            [new InvoiceLine("Farina", 2, "kg", 5, 10, 10)], []);
        var plan = new InvoicePurchasePlan(date, [new(1, flour.Id, 2, 1, MeasurementUnit.Kilogram, 5)]);
        using var db = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>().CreateDbContext();
        db.Database.ExecuteSqlRaw("CREATE TRIGGER fail_link BEFORE INSERT ON InvoicePurchases BEGIN SELECT RAISE(ABORT, 'test'); END;");
        await Assert.ThrowsAsync<DbUpdateException>(() => invoices.ConfirmPurchaseAsync(bill, false, plan, true));
        Assert.Empty(db.Invoices);
        Assert.Empty(db.Purchases);
        Assert.Empty(db.PurchaseItems);
        db.Database.ExecuteSqlRaw("DROP TRIGGER fail_link");
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, date, flour.Id, 2, 1000, 5) with { DocumentReference = "a/123" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmPurchaseAsync(bill, false, plan, true));
        Assert.Empty(db.Invoices);
        Assert.Single(db.Purchases);
    }

    [Fact]
    public async Task ConcurrentInvoiceConfirmationsCreateOnlyOnePurchase()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var invoices = services.GetRequiredService<InvoiceService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Mulino"));
        var date = new DateOnly(2026, 12, 23);
        var invoice = Invoice.Create(supplier.Id, "124", date, null, 10, 1, 11,
            [new InvoiceLine("Farina", 2, "kg", 5, 10, 10)], []);
        await invoices.ConfirmAsync(invoice, true);
        var plan = new InvoicePurchasePlan(date, [new(1, flour.Id, 2, 1, MeasurementUnit.Kilogram, 5)]);
        async Task<Exception?> Import() => await Record.ExceptionAsync(async () =>
        {
            await invoices.ConfirmPurchaseAsync(invoice, true, plan, true);
        });
        var results = await Task.WhenAll(Import(), Import());
        Assert.Single(results, error => error is null);
        var rejected = Assert.Single(results, error => error is not null);
        Assert.Contains("già acquisti collegati", Assert.IsType<InvalidOperationException>(rejected).Message);
        Assert.Single(await inventory.GetPurchaseHistoryAsync());
        Assert.Single(await invoices.LinkedAsync(invoice));
    }

    [Fact]
    public async Task ExpensesRespectInvoiceAcrossPeriodsAndExcludeVoids()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var expenses = services.GetRequiredService<ExpenseService>();
        var reports = services.GetRequiredService<ReportService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Mulino"));
        var date = new DateOnly(2026, 1, 31);
        var next = date.AddDays(1);
        var order = await inventory.CreatePurchaseAsync(Purchase(supplier.Id, date, flour.Id, 1, 1000, 100));
        var bill = Invoice.Create(supplier.Id, "1", date, null, 110, 11, 121, [], [order.Id]);
        await services.GetRequiredService<InvoiceService>().ConfirmAsync(bill, true);
        var input = new ExpenseInput(next, "Trasporti", "Consegna", 4m, bill.Id);
        var original = await expenses.SaveAsync(input);
        await Assert.ThrowsAsync<InvalidOperationException>(() => expenses.SaveAsync(input));
        await Assert.ThrowsAsync<InvalidOperationException>(() => expenses.SaveAsync(input with { Amount = 7 }));
        var updated = await expenses.SaveAsync(input with { Amount = 9.995m }, original);
        Assert.Equal(0m, Assert.Single(await expenses.BalancesAsync()).Remaining);
        await Assert.ThrowsAsync<InvalidOperationException>(() => expenses.VoidAsync(original));
        Assert.Equal(10m, (await reports.LoadAsync(next, next)).Total);
        var report = await reports.LoadAsync(date, next);
        Assert.Equal(110m, report.Total);
        Assert.Equal(2, report.Months.Count);
        Assert.Equal(10m, Assert.Single(report.Categories).Total);
        await expenses.VoidAsync(updated);
        Assert.True(Assert.Single(await expenses.ListAsync(next, next)).IsVoided);
        Assert.Equal(100m, (await reports.LoadAsync(date, next)).Total);
        Assert.Equal(10m, Assert.Single(await expenses.BalancesAsync()).Remaining);
    }

    [Fact]
    public async Task ImportedPurchaseCannotReuseInvoiceAmountAlreadyExpensed()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var invoices = services.GetRequiredService<InvoiceService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Mulino"));
        var date = new DateOnly(2026, 1, 1);
        var invoice = Invoice.Create(supplier.Id, "124", date, null, 10, 1, 11,
            [new InvoiceLine("Farina", 2, "kg", 5, 10, 10)], []);
        await invoices.ConfirmAsync(invoice, true);
        await services.GetRequiredService<ExpenseService>().SaveAsync(new(date, "Altro", "Servizio", 1, invoice.Id));
        var plan = new InvoicePurchasePlan(date, [new(1, flour.Id, 2, 1, MeasurementUnit.Kilogram, 5)]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.ConfirmPurchaseAsync(invoice, true, plan, true));
        Assert.Empty(await inventory.GetPurchaseHistoryAsync());
    }

    [Fact]
    public async Task ReportsNormalizeUnitsLimitDatesAndExportOnlyTheSelectedSnapshot()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var reports = services.GetRequiredService<ReportService>();
        var date = new DateOnly(2026, 2, 1);
        Assert.Empty((await reports.LoadAsync(date, date)).Months);
        await Assert.ThrowsAsync<ArgumentException>(() => reports.LoadAsync(date, date.AddDays(-1)));
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var first = await inventory.SaveSupplierAsync(NewSupplier("A"));
        var second = await inventory.SaveSupplierAsync(NewSupplier("B"));
        await inventory.CreatePurchaseAsync(Purchase(first.Id, date.AddDays(-1), flour.Id, 1, 500, 1));
        await inventory.CreatePurchaseAsync(Purchase(first.Id, date, flour.Id, 1, 1000, 2));
        await inventory.CreatePurchaseAsync(Purchase(second.Id, date.AddDays(1), flour.Id, 1, 1, 3, MeasurementUnit.Kilogram));
        await inventory.CreatePurchaseAsync(Purchase(second.Id, date.AddDays(2), flour.Id, 1, 1000, 99));
        var recipe = await services.GetRequiredService<RecipeManagementService>().SaveVersionAsync(
            NewRecipe("Pane", date, 2, 5, new RecipeLineInput(flour.Id, 400, MeasurementUnit.Gram)));
        await services.GetRequiredService<MenuService>().SaveAsync(null, "Pane", recipe, 5m);
        var expenses = services.GetRequiredService<ExpenseService>();
        await expenses.SaveAsync(new(date, "Varie", "=1+2;test", 2.45m));
        await expenses.SaveAsync(new(date, "varie", "Consegna", 1m));
        var report = await reports.LoadAsync(date, date.AddDays(1));
        Assert.Equal(2, report.PurchaseCount);
        Assert.Equal(8.45m, report.Total);
        Assert.Equal(2, Assert.Single(report.Categories).Count);
        Assert.Equal(50m, Assert.Single(report.Changes).Percent);
        Assert.Equal(1, report.RiseCount);
        Assert.Equal(1m, report.Suppliers[1].Difference);
        var dish = Assert.Single(report.Dishes);
        Assert.Equal(0.60m, dish.Cost);
        Assert.Equal(12m, dish.FoodCost);
        Assert.Equal(4.40m, dish.Margin);
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.csv");
        try
        {
            await reports.ExportAsync(report, path);
            var csv = await File.ReadAllTextAsync(path);
            Assert.Contains("'=1+2;test", csv);
            Assert.Contains("8,45", csv);
            Assert.DoesNotContain("2026-02-03", csv);
            await Assert.ThrowsAsync<IOException>(() => reports.ExportAsync(report, path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task PhaseEightBacksUpInvoicesAndSerializesCompetingCharges()
    {
        using var store = new TemporaryStore();
        store.Options.Paths.EnsureDataDirectory();
        using var services = new ServiceCollection().AddLogging().AddApplication()
            .AddInfrastructure(store.Options).BuildServiceProvider();
        var factory = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>();
        using (var context = factory.CreateDbContext())
            await context.GetService<IMigrator>().MigrateAsync("20261223011208_Phase7Invoices");
        var supplier = await services.GetRequiredService<InventoryManagementService>().SaveSupplierAsync(NewSupplier("A"));
        var date = new DateOnly(2026, 3, 10);
        var invoice = Invoice.Create(supplier.Id, "99", date, null, null, 2, 12, [], []);
        await services.GetRequiredService<InvoiceService>().ConfirmAsync(invoice, true);
        var initializer = services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync();
        await initializer.InitializeAsync();
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(store.Options.Paths.DataDirectory, "Backups"),
            "*beforemigration*.db"));
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = backup, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var query = connection.CreateCommand();
        query.CommandText = "SELECT count(*) FROM Invoices";
        Assert.Equal(1L, query.ExecuteScalar());
        query.CommandText = "SELECT count(*) FROM sqlite_master WHERE name='Expenses'";
        Assert.Equal(0L, query.ExecuteScalar());

        var expenses = services.GetRequiredService<ExpenseService>();
        Assert.Equal(10m, Assert.Single(await expenses.BalancesAsync()).Remaining);
        Task<Exception?> Charge(string name) => Record.ExceptionAsync(async () =>
        {
            await expenses.SaveAsync(new(date, "Altro", name, 6, invoice.Id));
        });
        var results = await Task.WhenAll(Charge("A"), Charge("B"));
        Assert.Single(results, e => e is null);
        Assert.Single(results, e => e is InvalidOperationException);
        Assert.Equal(4m, Assert.Single(await expenses.BalancesAsync()).Remaining);
    }

    [Fact]
    public async Task MissingPricesAndZeroBaselineDoNotProduceFictitiousMetrics()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("A"));
        var oil = await inventory.SaveIngredientAsync(NewIngredient("Olio", MeasurementUnit.Liter));
        var date = new DateOnly(2026, 3, 1);
        var id = await services.GetRequiredService<RecipeManagementService>().SaveVersionAsync(
            NewRecipe("Olio", date, 1, 5, new RecipeLineInput(oil.Id, 10, MeasurementUnit.Milliliter)));
        await services.GetRequiredService<MenuService>().SaveAsync(null, "Olio", id, 5);
        var reports = services.GetRequiredService<ReportService>();
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, date.AddDays(1), oil.Id, 1, 1, 0, MeasurementUnit.Liter));
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, date.AddDays(2), oil.Id, 1, 500, 3, MeasurementUnit.Milliliter));
        var empty = await reports.LoadAsync(date, date);
        Assert.Null(Assert.Single(empty.Dishes).Margin);
        Assert.Empty(empty.Changes);
        var report = await reports.LoadAsync(date, date.AddDays(2));
        Assert.Equal(6m, Assert.Single(report.Changes).Price);
        Assert.Null(Assert.Single(report.Changes).Percent);
        Assert.Null(Assert.Single(report.Suppliers).Difference);
        Assert.Equal(0, report.ComparableCount);
        Assert.Equal(0.06m, Assert.Single(report.Dishes).Cost);
    }

    private sealed class OfflineAssistant : ILocalAssistant
    {
        public Task<IReadOnlyList<string>> ModelsAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<string> ExplainAsync(string model, AssistantBrief brief, CancellationToken token) => throw new NotSupportedException();
    }

    [Fact]
    public async Task AssistantPreparesFinancialFactsOfflineWithoutSendingSensitiveDetails()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var assistant = new AssistantService(services.GetRequiredService<ReportService>(), new OfflineAssistant());
        var expenses = services.GetRequiredService<ExpenseService>();
        var date = new DateOnly(2026, 1, 10);
        await expenses.SaveAsync(new(date.AddDays(-1), "Utenze", "Privato", 80));
        await expenses.SaveAsync(new(date, "Utenze", "Identificativo riservato", 100));
        await expenses.SaveAsync(new(date.AddDays(1), "Utenze", "Futura", 999));
        await expenses.VoidAsync(await expenses.SaveAsync(new(date, "Voce annullata", "Privato", 100)));
        var brief = await assistant.PrepareAsync("Come sono cambiate le spese?", date, date, default);
        Assert.Contains("Utenze: 100,00 €", brief.Preview);
        Assert.Contains("80,00 €, 25%", brief.Preview);
        Assert.DoesNotContain("riservato", brief.Preview);
        Assert.DoesNotContain("Privato", brief.Preview);
        Assert.DoesNotContain("annullata", brief.Preview);
        Assert.DoesNotContain("999", brief.Preview);
        Assert.Equal(2, (await expenses.ListAsync(date, date)).Count);
    }

    [Fact]
    public async Task AssistantSelectsPricesSupplierPairsAndMenuByQuestionAndCutoff()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var assistant = new AssistantService(services.GetRequiredService<ReportService>(), new OfflineAssistant());
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var flour = await inventory.SaveIngredientAsync(NewIngredient("Farina", MeasurementUnit.Gram));
        var first = await inventory.SaveSupplierAsync(NewSupplier("Mulino A"));
        var second = await inventory.SaveSupplierAsync(NewSupplier("Mulino B"));
        var date = new DateOnly(2026, 2, 1);
        await inventory.CreatePurchaseAsync(Purchase(first.Id, date, flour.Id, 1, 500, 1) with { DocumentReference = "Riservato" });
        await inventory.CreatePurchaseAsync(Purchase(second.Id, date.AddDays(1), flour.Id, 1, 1000, 3));
        await inventory.CreatePurchaseAsync(Purchase(second.Id, date.AddDays(2), flour.Id, 1, 1000, 99));
        var recipe = await services.GetRequiredService<RecipeManagementService>().SaveVersionAsync(
            NewRecipe("Pane", date, 2, 5, new RecipeLineInput(flour.Id, 400, MeasurementUnit.Gram)));
        await services.GetRequiredService<MenuService>().SaveAsync(null, "Pane", recipe, 5m);
        async Task<string> Ask(string question) =>
            (await assistant.PrepareAsync(question, date, date.AddDays(1), default)).Preview;
        var prices = await Ask("Quali ingredienti sono aumentati?");
        Assert.Contains("50%", prices);
        Assert.DoesNotContain("Mulino", prices);
        Assert.DoesNotContain("Riservato", prices);
        var offers = await Ask("Quali fornitori sono convenienti?");
        Assert.Contains("Mulino A 2,00 €/kg", offers);
        Assert.Contains("Mulino B 3,00 €/kg", offers);
        var menu = await Ask("Piatti con food cost alto?");
        Assert.Contains("food cost 12%", menu);
        Assert.Contains("margine 4,40 €", menu);
        Assert.Contains("allergeni", await Ask("Alternative alla farina?"));
        Assert.Equal(3, (await inventory.GetPurchaseHistoryAsync()).Count);
    }

    [Fact]
    public async Task AssistantRestrictsRangeInputAndNumberOfRowsAndHonorsCancellation()
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var assistant = new AssistantService(services.GetRequiredService<ReportService>(), new OfflineAssistant());
        var date = new DateOnly(2026, 1, 1);
        await Assert.ThrowsAsync<ArgumentException>(() => assistant.PrepareAsync(" ", date, date, default));
        await Assert.ThrowsAsync<ArgumentException>(() => assistant.PrepareAsync(new string('x', 401), date, date, default));
        await Assert.ThrowsAsync<ArgumentException>(() => assistant.PrepareAsync("Test", date, date.AddDays(366), default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            assistant.PrepareAsync("Spese", date, date, new CancellationToken(true)));
        for (var i = 1; i <= 8; i++)
            await services.GetRequiredService<ExpenseService>().SaveAsync(new(date, $"Gruppo {i}", "Test", i));
        var result = await assistant.PrepareAsync("Spese", date, date, default);
        Assert.Equal(6, result.Facts.Count(s => s.StartsWith('•')));
        Assert.Contains("variazione non determinabile", result.Preview);
        Assert.Contains("36,00 €", result.Preview);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(101)]
    public async Task ReportsPreserveSparsePriceHistoryAndRecipeOnlyIngredients(int ingredientCount)
    {
        using var store = new TemporaryStore();
        using var services = await CreateServicesAsync(store.Options);
        var inventory = services.GetRequiredService<InventoryManagementService>();
        var supplier = await inventory.SaveSupplierAsync(NewSupplier("Fattoria"));
        var day = new DateOnly(2026, 10, 10);
        var rare = await inventory.SaveIngredientAsync(NewIngredient("Raro", MeasurementUnit.Gram));
        await inventory.CreatePurchaseAsync(Purchase(supplier.Id, day.AddYears(-2), rare.Id, 1, 1000, 3));
        var recipe = await services.GetRequiredService<RecipeManagementService>().SaveVersionAsync(
            NewRecipe("Piatto", day, 1, 5, new RecipeLineInput(rare.Id, 100, MeasurementUnit.Gram)));
        await services.GetRequiredService<MenuService>().SaveAsync(null, "Piatto", recipe, 5);
        var current = new List<PurchaseLineInput>();
        for (var i = 0; i < ingredientCount; ++i)
        {
            var item = await inventory.SaveIngredientAsync(NewIngredient($"Prodotto {i}", MeasurementUnit.Gram));
            await inventory.CreatePurchaseAsync(Purchase(supplier.Id, day.AddDays(-1 - i), item.Id, 1, 500, 1));
            current.Add(new PurchaseLineInput(item.Id, 1, 1000, MeasurementUnit.Gram, 3));
        }
        await inventory.CreatePurchaseAsync(new PurchaseInput(supplier.Id, day, null, null, current));
        var report = await services.GetRequiredService<ReportService>().LoadAsync(day, day);
        Assert.Equal(ingredientCount, report.ComparableCount);
        Assert.Equal(ingredientCount, report.Purchases.Count);
        Assert.All(report.Changes, change => Assert.Equal(50m, change.Percent));
        Assert.Equal(0.30m, Assert.Single(report.Dishes).Cost);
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
            Options.ClearPool();
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
    }
}
