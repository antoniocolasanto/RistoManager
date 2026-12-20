using RistoManager.Core.Domain;
using RistoManager.Core.Units;

namespace RistoManager.Application.Management;

/// <summary>Validates and coordinates ingredient, supplier and purchase use cases.</summary>
public sealed class InventoryManagementService(IInventoryDataStore store)
{
    public Task<IReadOnlyList<Ingredient>> GetIngredientsAsync(
        string? search = null,
        bool includeArchived = false,
        CancellationToken cancellationToken = default) =>
        store.GetIngredientsAsync(search, includeArchived, cancellationToken);

    public async Task<Ingredient> SaveIngredientAsync(IngredientInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var nutrition = NutritionProfile.CreateOptional(
            input.NutritionBasisQuantity,
            input.NutritionBasisUnit,
            input.CaloriesPerBasis,
            input.ProteinGramsPerBasis,
            input.CarbohydrateGramsPerBasis,
            input.FatGramsPerBasis);

        if (input.Id is null)
        {
            var ingredient = Ingredient.Create(input.Name, input.Category, input.Description, input.BaseUnit, nutrition);
            await store.SaveIngredientAsync(ingredient, isNew: true, cancellationToken);
            return ingredient;
        }

        var existing = await store.GetIngredientAsync(input.Id.Value, cancellationToken)
            ?? throw new InvalidOperationException("L'ingrediente selezionato non esiste più.");
        if (MeasurementUnitConverter.GetFamily(existing.BaseUnit) != MeasurementUnitConverter.GetFamily(input.BaseUnit)
            && await store.IsIngredientReferencedAsync(existing.Id, cancellationToken))
        {
            throw new InvalidOperationException(
                "Non si può cambiare la famiglia di misura di un ingrediente già usato in acquisti o ricette. Creare un nuovo ingrediente per la nuova unità.");
        }

        existing.Update(input.Name, input.Category, input.Description, input.BaseUnit, nutrition);
        await store.SaveIngredientAsync(existing, isNew: false, cancellationToken);
        return existing;
    }

    public Task ArchiveIngredientAsync(Guid id, CancellationToken cancellationToken = default) =>
        ChangeIngredientArchiveStateAsync(id, archived: true, cancellationToken);

    public Task RestoreIngredientAsync(Guid id, CancellationToken cancellationToken = default) =>
        ChangeIngredientArchiveStateAsync(id, archived: false, cancellationToken);

    public Task<IReadOnlyList<Supplier>> GetSuppliersAsync(
        string? search = null,
        bool includeArchived = false,
        CancellationToken cancellationToken = default) =>
        store.GetSuppliersAsync(search, includeArchived, cancellationToken);

    public async Task<Supplier> SaveSupplierAsync(SupplierInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Id is null)
        {
            var supplier = Supplier.Create(input.Name, input.ContactName, input.Email, input.Phone, input.Address, input.Notes);
            await store.SaveSupplierAsync(supplier, isNew: true, cancellationToken);
            return supplier;
        }

        var existing = await store.GetSupplierAsync(input.Id.Value, cancellationToken)
            ?? throw new InvalidOperationException("Il fornitore selezionato non esiste più.");
        existing.Update(input.Name, input.ContactName, input.Email, input.Phone, input.Address, input.Notes);
        await store.SaveSupplierAsync(existing, isNew: false, cancellationToken);
        return existing;
    }

    public Task ArchiveSupplierAsync(Guid id, CancellationToken cancellationToken = default) =>
        ChangeSupplierArchiveStateAsync(id, archived: true, cancellationToken);

    public Task RestoreSupplierAsync(Guid id, CancellationToken cancellationToken = default) =>
        ChangeSupplierArchiveStateAsync(id, archived: false, cancellationToken);

    public async Task<Purchase> CreatePurchaseAsync(PurchaseInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Lines);
        var supplier = await store.GetSupplierAsync(input.SupplierId, cancellationToken)
            ?? throw new InvalidOperationException("Selezionare un fornitore esistente.");
        if (supplier.IsArchived)
        {
            throw new InvalidOperationException("Un fornitore archiviato non può essere usato per un nuovo acquisto.");
        }

        var ingredientIds = input.Lines.Select(line => line.IngredientId).Distinct().ToArray();
        var ingredients = (await store.GetIngredientsByIdsAsync(ingredientIds, cancellationToken))
            .ToDictionary(ingredient => ingredient.Id);
        var drafts = new List<PurchaseLineDraft>(input.Lines.Count);
        foreach (var line in input.Lines)
        {
            if (!ingredients.TryGetValue(line.IngredientId, out var ingredient))
            {
                throw new InvalidOperationException("Una riga dell'acquisto fa riferimento a un ingrediente non più disponibile.");
            }

            if (ingredient.IsArchived)
            {
                throw new InvalidOperationException($"L'ingrediente '{ingredient.Name}' è archiviato e non può essere acquistato.");
            }

            drafts.Add(new PurchaseLineDraft(
                ingredient.Id,
                ingredient.Name,
                ingredient.BaseUnit,
                line.PackageCount,
                line.PackageContentQuantity,
                line.PackageContentUnit,
                line.PricePerPackage));
        }

        var purchase = Purchase.Create(
            input.SupplierId,
            input.PurchaseDate,
            input.DocumentReference,
            input.Notes,
            drafts);
        await store.AddPurchaseAsync(purchase, cancellationToken);
        return purchase;
    }

    public Task<IReadOnlyList<PurchaseHistoryEntry>> GetPurchaseHistoryAsync(
        string? search = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        if (from is not null && to is not null && from > to)
        {
            throw new ArgumentException("La data iniziale non può essere successiva alla data finale.");
        }

        return store.GetPurchaseHistoryAsync(search, from, to, cancellationToken);
    }

    public async Task<IReadOnlyList<PurchaseHistoryEntry>> GetIngredientPriceHistoryAsync(
        Guid ingredientId,
        CancellationToken cancellationToken = default)
    {
        if (await store.GetIngredientAsync(ingredientId, cancellationToken) is null)
        {
            throw new InvalidOperationException("L'ingrediente selezionato non esiste più.");
        }

        var history = await store.GetIngredientPriceHistoryAsync(ingredientId, cancellationToken);
        return history.Select((entry, index) =>
        {
            var previous = index + 1 < history.Count ? history[index + 1].PricePerFamilyBaseUnit : (decimal?)null;
            decimal? percentage = previous is > 0
                ? Math.Round((entry.PricePerFamilyBaseUnit / previous.Value - 1m) * 100m, 2, MidpointRounding.AwayFromZero)
                : null;
            return entry with { PercentageChangeFromPrevious = percentage };
        }).ToArray();
    }

    private async Task ChangeIngredientArchiveStateAsync(Guid id, bool archived, CancellationToken cancellationToken)
    {
        var ingredient = await store.GetIngredientAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("L'ingrediente selezionato non esiste più.");
        if (archived)
        {
            ingredient.Archive();
        }
        else
        {
            ingredient.Restore();
        }

        await store.SaveIngredientAsync(ingredient, isNew: false, cancellationToken);
    }

    private async Task ChangeSupplierArchiveStateAsync(Guid id, bool archived, CancellationToken cancellationToken)
    {
        var supplier = await store.GetSupplierAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("Il fornitore selezionato non esiste più.");
        if (archived)
        {
            supplier.Archive();
        }
        else
        {
            supplier.Restore();
        }

        await store.SaveSupplierAsync(supplier, isNew: false, cancellationToken);
    }
}
