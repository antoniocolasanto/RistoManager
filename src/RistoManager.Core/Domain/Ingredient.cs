using RistoManager.Core.Units;

namespace RistoManager.Core.Domain;

public sealed class Ingredient
{
    private Ingredient()
    {
        Name = string.Empty;
    }

    private Ingredient(
        Guid id,
        string name,
        string? category,
        string? description,
        MeasurementUnit baseUnit,
        NutritionProfile? nutrition)
    {
        Id = id;
        Name = string.Empty;
        Update(name, category, description, baseUnit, nutrition);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }
    public string? Category { get; private set; }
    public string? Description { get; private set; }
    public MeasurementUnit BaseUnit { get; private set; }
    public NutritionProfile? Nutrition { get; private set; }
    public bool IsArchived { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static Ingredient Create(
        string name,
        string? category,
        string? description,
        MeasurementUnit baseUnit,
        NutritionProfile? nutrition)
    {
        var now = DateTimeOffset.UtcNow;
        var ingredient = new Ingredient(Guid.NewGuid(), name, category, description, baseUnit, nutrition)
        {
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        return ingredient;
    }

    public void Update(
        string name,
        string? category,
        string? description,
        MeasurementUnit baseUnit,
        NutritionProfile? nutrition)
    {
        var normalizedName = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedName) || normalizedName.Length > 160)
        {
            throw new ArgumentException("Il nome dell'ingrediente è obbligatorio e non può superare 160 caratteri.", nameof(name));
        }

        if (category?.Length > 100 || description?.Length > 2_000)
        {
            throw new ArgumentException("La categoria o la descrizione supera la lunghezza consentita.");
        }

        var family = MeasurementUnitConverter.GetFamily(baseUnit);
        if (nutrition is not null && MeasurementUnitConverter.GetFamily(nutrition.BasisUnit) != family)
        {
            throw new InvalidOperationException("L'unità della base nutrizionale deve appartenere alla stessa famiglia dell'ingrediente.");
        }

        Name = normalizedName;
        Category = NormalizeOptional(category);
        Description = NormalizeOptional(description);
        BaseUnit = baseUnit;
        Nutrition = nutrition;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Archive()
    {
        IsArchived = true;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Restore()
    {
        IsArchived = false;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    private static string? NormalizeOptional(string? value)
    {
        var normalized = value?.Trim();
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }
}
