using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage;

internal sealed class SqliteInvoiceStore(IDbContextFactory<RistoManagerDbContext> factory) : IInvoiceStore
{
    public Task<IReadOnlyList<InvoiceSummary>> SearchAsync(string search, CancellationToken token) =>
        Task.Run<IReadOnlyList<InvoiceSummary>>(() =>
        {
            using var db = factory.CreateDbContext();
            var term = search.ToUpperInvariant();
            return (from invoice in db.Invoices.AsNoTracking()
                    join supplier in db.Suppliers on invoice.SupplierId equals supplier.Id
                    where invoice.Number.Contains(term) || supplier.Name.ToUpper().Contains(term)
                    orderby invoice.Date descending, invoice.Number
                    select new InvoiceSummary(invoice.Id, invoice.Date, invoice.Number, supplier.Name,
                        invoice.Total, invoice.FileName)).ToArray();
        }, token);

    public Task<Invoice> GetAsync(Guid id, CancellationToken token) => Task.Run(() =>
    {
        using var db = factory.CreateDbContext();
        return db.Invoices.AsNoTracking().AsSplitQuery().Include(i => i.Lines.OrderBy(l => l.Position)).Include(i => i.Purchases)
            .Single(i => i.Id == id);
    }, token);

    public Task<IReadOnlyList<PurchaseOption>> PurchasesAsync(Guid supplierId, Guid? invoiceId, CancellationToken token) =>
        Task.Run<IReadOnlyList<PurchaseOption>>(() =>
        {
            using var db = factory.CreateDbContext();
            var purchases = db.Purchases.AsNoTracking().Where(p => p.SupplierId == supplierId);
            var links = db.Set<InvoicePurchase>();
            purchases = invoiceId.HasValue
                ? purchases.Where(p => links.Any(l => l.PurchaseId == p.Id && l.InvoiceId == invoiceId))
                : purchases.Where(p => !links.Any(l => l.PurchaseId == p.Id));
            return purchases
                .OrderByDescending(p => p.PurchaseDate).Include(p => p.Items).AsEnumerable()
                .Select(p => new PurchaseOption(p.Id, p.PurchaseDate, p.DocumentReference, p.Total)).ToArray();
        }, token);

    public Task InsertAsync(Invoice invoice, CancellationToken token) => Task.Run(() =>
    {
        using var db = factory.CreateDbContext();
        using var transaction = db.Database.BeginTransaction();
        if (!db.Suppliers.Any(s => s.Id == invoice.SupplierId && !s.IsArchived))
            throw new InvalidOperationException("Scegliere un fornitore attivo.");
        var ids = invoice.Purchases.Select(x => x.PurchaseId).ToArray();
        if (ids.Length > 0 && db.Purchases.Count(p => p.SupplierId == invoice.SupplierId && ids.Contains(p.Id)) != ids.Length)
            throw new InvalidOperationException("Acquisto assente o associato a un altro fornitore.");
        try
        {
            db.Invoices.Add(invoice);
            db.SaveChanges();
            transaction.Commit();
        }
        catch (DbUpdateException error) when (error.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            throw new InvalidOperationException("Fattura già registrata per il fornitore e l'anno o acquisto già collegato.", error);
        }
    }, token);
}
