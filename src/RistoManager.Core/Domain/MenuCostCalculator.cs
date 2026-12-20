namespace RistoManager.Core.Domain;

public static class MenuCostCalculator
{
    // Build an isolated calculation input. Never attach it to the saved recipe.
    public static RecipeCostResult Calculate(RecipeVersion version, DateOnly date,
        IReadOnlyDictionary<Guid, decimal> prices, decimal sellingPrice,
        Guid? lineId = null, Ingredient? replacement = null)
    {
        if (lineId.HasValue != (replacement is not null))
            throw new InvalidOperationException("Selezionare sia la riga sia l'ingrediente sostitutivo.");

        if (replacement is not null)
        {
            var original = version.Lines.SingleOrDefault(line => line.Id == lineId)
                ?? throw new InvalidOperationException("Riga non presente nella versione selezionata.");
            if (replacement.IsArchived || replacement.Id == original.IngredientId)
                throw new InvalidOperationException("Scegliere un ingrediente attivo diverso dall'originale.");
        }

        var drafts = version.Lines.OrderBy(line => line.LineNumber).Select(line =>
            line.Id == lineId && replacement is not null
                ? new RecipeLineDraft(replacement.Id, replacement.Name, replacement.BaseUnit,
                    line.Quantity, line.Unit, replacement.Nutrition)
                : new RecipeLineDraft(line.IngredientId, line.IngredientNameAtVersion, line.Unit,
                    line.Quantity, line.Unit, line.NutritionSnapshot));
        var input = RecipeVersion.Create(version.RecipeId, version.VersionNumber, version.EffectiveFrom,
            version.Servings, MenuDish.NormalizePrice(sellingPrice), drafts);
        return RecipeCostCalculator.Calculate(input, date, prices);
    }
}
