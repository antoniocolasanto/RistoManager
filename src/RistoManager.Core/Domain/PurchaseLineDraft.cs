using RistoManager.Core.Units;

namespace RistoManager.Core.Domain;

public sealed record PurchaseLineDraft(
    Guid IngredientId,
    string IngredientName,
    MeasurementUnit IngredientBaseUnit,
    decimal PackageCount,
    decimal PackageContentQuantity,
    MeasurementUnit PackageContentUnit,
    decimal PricePerPackage);
