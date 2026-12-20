using RistoManager.Core.Units;

namespace RistoManager.Application.Management;

public sealed record PurchaseInput(
    Guid SupplierId,
    DateOnly PurchaseDate,
    string? DocumentReference,
    string? Notes,
    IReadOnlyList<PurchaseLineInput> Lines);

public sealed record PurchaseLineInput(
    Guid IngredientId,
    decimal PackageCount,
    decimal PackageContentQuantity,
    MeasurementUnit PackageContentUnit,
    decimal PricePerPackage);
