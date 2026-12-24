using RistoManager.Core.Domain;

namespace RistoManager.Application.Management;

public sealed record InvoiceSummary(Guid Id, DateOnly Date, string Number, string Supplier, decimal Total, string? FileName);
public sealed record PurchaseOption(Guid Id, DateOnly Date, string? Reference, decimal Total);

public interface IInvoiceStore
{
    Task<IReadOnlyList<InvoiceSummary>> SearchAsync(string search, CancellationToken token);
    Task<Invoice> GetAsync(Guid id, CancellationToken token);
    Task<IReadOnlyList<PurchaseOption>> PurchasesAsync(Guid supplierId, Guid? invoiceId, CancellationToken token);
    Task InsertAsync(Invoice invoice, CancellationToken token);
    Task<Purchase> ImportAsync(Invoice invoice, bool archived, InvoicePurchasePlan plan, CancellationToken token);
}

public sealed class InvoiceService(IInvoiceStore store)
{
    public Task<Purchase> ConfirmPurchaseAsync(Invoice invoice, bool archived, InvoicePurchasePlan plan,
        bool confirmed, CancellationToken token = default)
    {
        if (!confirmed) throw new InvalidOperationException("Confermare le righe prima di creare l'acquisto.");
        InvoicePurchaseReview.CheckInvoice(invoice);
        return store.ImportAsync(invoice, archived, plan with { Lines = plan.Lines.ToArray() }, token);
    }

    public Task<IReadOnlyList<InvoiceSummary>> SearchAsync(string search = "", CancellationToken token = default)
        => store.SearchAsync(search.Trim(), token);

    public Task<Invoice> GetAsync(Guid id, CancellationToken token = default) => store.GetAsync(id, token);

    public Task<IReadOnlyList<PurchaseOption>> AvailableAsync(Guid supplierId, CancellationToken token = default)
        => store.PurchasesAsync(supplierId, null, token);

    public Task<IReadOnlyList<PurchaseOption>> LinkedAsync(Invoice invoice, CancellationToken token = default)
        => store.PurchasesAsync(invoice.SupplierId, invoice.Id, token);

    public Task ConfirmAsync(Invoice invoice, bool confirmed, CancellationToken token = default)
    {
        if (!confirmed) throw new InvalidOperationException("Confermare i dati prima del salvataggio.");
        return store.InsertAsync(invoice, token);
    }
}
