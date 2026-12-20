using RistoManager.Core.Units;

namespace RistoManager.UI.ViewModels;

public sealed record PurchaseLineForm(
    Guid IngredientId,
    string IngredientName,
    decimal PackageCount,
    decimal PackageContentQuantity,
    MeasurementUnit PackageContentUnit,
    decimal PricePerPackage,
    decimal LineTotal);
