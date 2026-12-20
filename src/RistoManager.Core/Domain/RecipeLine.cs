using RistoManager.Core.Units;

namespace RistoManager.Core.Domain;

public sealed class RecipeLine
{
    private RecipeLine()
    {
        IngredientNameAtVersion = string.Empty;
    }

    private RecipeLine(Guid recipeVersionId, int lineNumber, RecipeLineDraft draft)
    {
        if (draft.IngredientId == Guid.Empty || draft.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), "L'ingrediente e una quantità positiva sono obbligatori.");
        }

        var name = draft.IngredientName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Il nome dell'ingrediente nella ricetta è obbligatorio.", nameof(draft));
        }

        if (MeasurementUnitConverter.GetFamily(draft.IngredientBaseUnit)
            != MeasurementUnitConverter.GetFamily(draft.Unit))
        {
            throw new InvalidOperationException("L'unità della ricetta deve appartenere alla stessa famiglia dell'ingrediente.");
        }

        if (draft.NutritionSnapshot is not null
            && MeasurementUnitConverter.GetFamily(draft.NutritionSnapshot.BasisUnit)
            != MeasurementUnitConverter.GetFamily(draft.Unit))
        {
            throw new InvalidOperationException("La base nutrizionale non è compatibile con l'unità della ricetta.");
        }

        Id = Guid.NewGuid();
        RecipeVersionId = recipeVersionId;
        LineNumber = lineNumber;
        IngredientId = draft.IngredientId;
        IngredientNameAtVersion = name;
        Quantity = draft.Quantity;
        Unit = draft.Unit;
        NutritionSnapshot = draft.NutritionSnapshot;
    }

    public Guid Id { get; private set; }
    public Guid RecipeVersionId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid IngredientId { get; private set; }
    public string IngredientNameAtVersion { get; private set; }
    public decimal Quantity { get; private set; }
    public MeasurementUnit Unit { get; private set; }
    public NutritionProfile? NutritionSnapshot { get; private set; }

    internal static RecipeLine Create(Guid recipeVersionId, int lineNumber, RecipeLineDraft draft) =>
        new(recipeVersionId, lineNumber, draft);
}
