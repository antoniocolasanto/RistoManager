using RistoManager.Core.Financial;
using RistoManager.Core.Units;

namespace RistoManager.Core.Domain;

/// <summary>One immutable purchase event line. Equal prices remain separate records.</summary>
public sealed class PurchaseItem
{
    private PurchaseItem()
    {
        IngredientNameAtPurchase = string.Empty;
    }

    private PurchaseItem(Guid purchaseId, int lineNumber, PurchaseLineDraft draft, DateTimeOffset recordedAtUtc)
    {
        if (draft.IngredientId == Guid.Empty)
        {
            throw new ArgumentException("L'ingrediente della riga è obbligatorio.", nameof(draft));
        }

        if (draft.PackageCount <= 0 || draft.PackageContentQuantity <= 0 || draft.PricePerPackage < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), "Quantità e contenuto della confezione devono essere positivi; il prezzo non può essere negativo.");
        }

        var ingredientName = draft.IngredientName?.Trim();
        if (string.IsNullOrWhiteSpace(ingredientName))
        {
            throw new ArgumentException("Il nome dell'ingrediente al momento dell'acquisto è obbligatorio.", nameof(draft));
        }

        if (MeasurementUnitConverter.GetFamily(draft.IngredientBaseUnit)
            != MeasurementUnitConverter.GetFamily(draft.PackageContentUnit))
        {
            throw new InvalidOperationException("L'unità della confezione deve appartenere alla stessa famiglia dell'ingrediente.");
        }

        Id = Guid.NewGuid();
        PurchaseId = purchaseId;
        IngredientId = draft.IngredientId;
        IngredientNameAtPurchase = ingredientName;
        LineNumber = lineNumber;
        PackageCount = draft.PackageCount;
        PackageContentQuantity = draft.PackageContentQuantity;
        PackageContentUnit = draft.PackageContentUnit;
        PricePerPackage = FinancialPrecision.RoundPackagePrice(draft.PricePerPackage);
        LineTotal = FinancialPrecision.RoundCurrency(PackageCount * PricePerPackage);
        RecordedAtUtc = recordedAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid PurchaseId { get; private set; }
    public Guid IngredientId { get; private set; }
    public string IngredientNameAtPurchase { get; private set; }
    public int LineNumber { get; private set; }
    public decimal PackageCount { get; private set; }
    public decimal PackageContentQuantity { get; private set; }
    public MeasurementUnit PackageContentUnit { get; private set; }
    public decimal PricePerPackage { get; private set; }
    public decimal LineTotal { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }

    public decimal PricePerFamilyBaseUnit
    {
        get
        {
            var totalContent = MeasurementUnitConverter.ToFamilyBase(
                PackageCount * PackageContentQuantity,
                PackageContentUnit);
            return LineTotal / totalContent;
        }
    }

    internal static PurchaseItem Create(
        Guid purchaseId,
        int lineNumber,
        PurchaseLineDraft draft,
        DateTimeOffset recordedAtUtc) => new(purchaseId, lineNumber, draft, recordedAtUtc);
}
