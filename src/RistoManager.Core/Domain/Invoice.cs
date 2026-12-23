using RistoManager.Core.Financial;

namespace RistoManager.Core.Domain;

public sealed class Invoice
{
    private Invoice() { }

    public Guid Id { get; private set; }
    public Guid SupplierId { get; private set; }
    public string Number { get; private set; } = "";
    public DateOnly Date { get; private set; }
    public int Year { get; private set; }
    public string? VatNumber { get; private set; }
    public decimal? Net { get; private set; }
    public decimal? Tax { get; private set; }
    public decimal Total { get; private set; }
    public string? FileName { get; private set; }
    public byte[]? Original { get; private set; }
    public string? SourceText { get; private set; }
    public IReadOnlyCollection<InvoiceLine> Lines { get; private set; } = new List<InvoiceLine>();
    public IReadOnlyCollection<InvoicePurchase> Purchases { get; private set; } = new List<InvoicePurchase>();

    public static Invoice Create(Guid supplierId, string number, DateOnly date, string? vatNumber,
        decimal? net, decimal? tax, decimal total, IEnumerable<InvoiceLine> lines,
        IEnumerable<Guid> purchaseIds, string? fileName = null, byte[]? original = null, string? sourceText = null)
    {
        if (supplierId == Guid.Empty || date == default || string.IsNullOrWhiteSpace(number) || number.Length > 100)
            throw new ArgumentException("Indicare fornitore, numero e data della fattura.");
        if (total < 0 || tax < 0 || net < 0)
            throw new ArgumentException("Gli importi di testata devono essere positivi o zero.");
        if (net.HasValue && tax.HasValue && FinancialPrecision.RoundCurrency(net.Value)
            + FinancialPrecision.RoundCurrency(tax.Value) != FinancialPrecision.RoundCurrency(total))
            throw new ArgumentException("Verificare imponibile e IVA. La loro somma deve corrispondere al totale.");
        if ((original is null) != (fileName is null) || original?.Length is 0 or > 20 * 1024 * 1024)
            throw new ArgumentException("Allegato vuoto, incompleto o superiore a 20 MB.");
        if (sourceText?.Length > 200_000 || vatNumber?.Length > 32)
            throw new ArgumentException("Testo o identificativo fiscale troppo lungo.");

        var id = Guid.NewGuid();
        return new Invoice
        {
            Id = id, SupplierId = supplierId, Number = number.Trim().ToUpperInvariant(), Date = date, Year = date.Year,
            VatNumber = vatNumber?.Trim(), Total = FinancialPrecision.RoundCurrency(total),
            Net = net is decimal n ? FinancialPrecision.RoundCurrency(n) : null,
            Tax = tax is decimal t ? FinancialPrecision.RoundCurrency(t) : null,
            Lines = lines.Select((line, index) => line.Validated(id, index + 1)).ToList(),
            Purchases = purchaseIds.Distinct().Select(p => new InvoicePurchase(id, p)).ToList(),
            FileName = fileName, Original = original?.ToArray(), SourceText = sourceText
        };
    }
}

public sealed record InvoicePurchase(Guid InvoiceId, Guid PurchaseId);

public sealed record InvoiceLine(string Description, decimal? Quantity, string? Unit, decimal? UnitPrice,
    decimal? Amount, decimal? VatRate)
{
    public Guid InvoiceId { get; private init; }
    public int Position { get; private init; }

    internal InvoiceLine Validated(Guid id, int position)
    {
        if (string.IsNullOrWhiteSpace(Description) || Description.Length > 500 || Unit?.Length > 24 ||
            Quantity is <= 0 || VatRate is < 0 or > 100)
            throw new ArgumentException($"Controllare descrizione, quantità, unità e aliquota della riga {position}.");
        return this with
        {
            InvoiceId = id, Position = position, Description = Description.Trim(), Unit = Unit?.Trim(),
            UnitPrice = UnitPrice is decimal p ? FinancialPrecision.RoundPackagePrice(p) : null,
            Amount = Amount is decimal a ? FinancialPrecision.RoundCurrency(a) : null,
            VatRate = VatRate is decimal v ? FinancialPrecision.RoundPercentage(v) : null
        };
    }
}
