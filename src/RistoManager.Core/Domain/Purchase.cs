namespace RistoManager.Core.Domain;

public sealed class Purchase
{
    private readonly List<PurchaseItem> _items = [];

    private Purchase()
    {
        DocumentReference = null;
        Notes = null;
    }

    private Purchase(Guid id, Guid supplierId, DateOnly purchaseDate, string? documentReference, string? notes)
    {
        if (supplierId == Guid.Empty)
        {
            throw new ArgumentException("Il fornitore è obbligatorio.", nameof(supplierId));
        }

        Id = id;
        SupplierId = supplierId;
        PurchaseDate = purchaseDate;
        DocumentReference = NormalizeOptional(documentReference, 160, nameof(documentReference));
        Notes = NormalizeOptional(notes, 2_000, nameof(notes));
    }

    public Guid Id { get; private set; }
    public Guid SupplierId { get; private set; }
    public DateOnly PurchaseDate { get; private set; }
    public string? DocumentReference { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public IReadOnlyCollection<PurchaseItem> Items => _items.AsReadOnly();

    public decimal Total => _items.Sum(item => item.LineTotal);

    public static Purchase Create(
        Guid supplierId,
        DateOnly purchaseDate,
        string? documentReference,
        string? notes,
        IEnumerable<PurchaseLineDraft> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var lineList = lines.ToArray();
        if (lineList.Length == 0)
        {
            throw new ArgumentException("Un acquisto deve contenere almeno una riga.", nameof(lines));
        }

        var now = DateTimeOffset.UtcNow;
        var purchase = new Purchase(Guid.NewGuid(), supplierId, purchaseDate, documentReference, notes)
        {
            CreatedAtUtc = now
        };

        for (var index = 0; index < lineList.Length; index++)
        {
            purchase._items.Add(PurchaseItem.Create(purchase.Id, index + 1, lineList[index], now.AddTicks(index)));
        }

        return purchase;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            return null;
        }

        if (normalized.Length > maxLength)
        {
            throw new ArgumentException($"Il campo {parameterName} supera {maxLength} caratteri.", parameterName);
        }

        return normalized;
    }
}
