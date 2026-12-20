using RistoManager.Core.Units;

namespace RistoManager.Application.Management;

public sealed record RecipeInput(
    Guid? Id,
    string Name,
    string? Description,
    DateOnly EffectiveFrom,
    int Servings,
    decimal? SellingPricePerServing,
    IReadOnlyList<RecipeLineInput> Lines);

public sealed record RecipeLineInput(
    Guid IngredientId,
    decimal Quantity,
    MeasurementUnit Unit);

public sealed record RecipeListEntry(
    Guid Id,
    string Name,
    string? Description,
    bool IsArchived,
    int? CurrentVersionNumber,
    DateOnly? CurrentVersionEffectiveFrom,
    int? CurrentServings,
    decimal? CurrentSellingPricePerServing);

public sealed record RecipeVersionEntry(
    Guid Id,
    int VersionNumber,
    DateOnly EffectiveFrom,
    int Servings,
    decimal? SellingPricePerServing,
    int LineCount)
{
    public string DisplayName => $"Versione {VersionNumber} · dal {EffectiveFrom:dd/MM/yyyy} · {Servings} {(Servings == 1 ? "porzione" : "porzioni")}";
}

public sealed record RecipeLineEntry(
    Guid IngredientId,
    string IngredientName,
    decimal Quantity,
    MeasurementUnit Unit);

public sealed record RecipeDetails(
    Guid Id,
    string Name,
    string? Description,
    bool IsArchived,
    IReadOnlyList<RecipeVersionEntry> Versions,
    IReadOnlyList<RecipeLineEntry> CurrentLines);
