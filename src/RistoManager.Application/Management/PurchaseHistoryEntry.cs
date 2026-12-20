using RistoManager.Core.Units;

namespace RistoManager.Application.Management;

public sealed record PurchaseHistoryEntry(
    Guid PurchaseId,
    DateOnly PurchaseDate,
    DateTimeOffset RecordedAtUtc,
    string SupplierName,
    string? DocumentReference,
    Guid IngredientId,
    string IngredientNameAtPurchase,
    int LineNumber,
    decimal PackageCount,
    decimal PackageContentQuantity,
    MeasurementUnit PackageContentUnit,
    decimal PricePerPackage,
    decimal LineTotal,
    decimal PricePerFamilyBaseUnit,
    decimal? PercentageChangeFromPrevious = null);
