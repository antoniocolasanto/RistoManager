namespace RistoManager.Application.Management;

public sealed record InvoiceImport(string FileName, byte[] Bytes, string Text, string Status, InvoiceFields Fields);
public sealed record InvoiceFields(string Supplier, string Number, string Date, string VatNumber,
    string Net, string Tax, string Total, IReadOnlyList<InvoiceRow> Rows);

// Keep unconfirmed values as text so a recognition error is visible and editable.
public sealed class InvoiceRow
{
    public string Description { get; set; } = "";
    public string Quantity { get; set; } = "";
    public string Unit { get; set; } = "";
    public string UnitPrice { get; set; } = "";
    public string Amount { get; set; } = "";
    public string VatRate { get; set; } = "";
}

public interface IInvoiceReader
{
    Task<InvoiceImport> ReadAsync(string path, bool forceOcr, CancellationToken token);
    Task ExportAsync(string destination, byte[] bytes, CancellationToken token);
}
