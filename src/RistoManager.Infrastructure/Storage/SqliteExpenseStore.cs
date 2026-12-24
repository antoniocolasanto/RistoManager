using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage;

internal sealed class SqliteExpenseStore(IDbContextFactory<RistoManagerDbContext> factory) : IExpenseStore
{
    public Task<IReadOnlyList<InvoiceBalance>> BalancesAsync(CancellationToken token) =>
        Task.Run<IReadOnlyList<InvoiceBalance>>(() =>
        {
            using var db = factory.CreateDbContext();
            return ReadBalances(db);
        }, token);

    // All dates count toward the ceiling, even when the report covers just one month.
    // Materialize decimal amounts before summing so SQLite never converts them to REAL.
    private static InvoiceBalance[] ReadBalances(RistoManagerDbContext db, Guid? id = null, Guid? except = null)
    {
        var purchases = (from link in db.Set<InvoicePurchase>()
                         join item in db.PurchaseItems on link.PurchaseId equals item.PurchaseId
                         where id == null || link.InvoiceId == id
                         select new { link.InvoiceId, item.LineTotal })
            .AsEnumerable().GroupBy(x => x.InvoiceId).ToDictionary(g => g.Key, g => g.Sum(x => x.LineTotal));
        var expenses = db.Expenses.Where(e => !e.IsVoided && e.InvoiceId != null &&
                (id == null || e.InvoiceId == id) && (except == null || e.Id != except))
            .Select(e => new { e.InvoiceId, e.Amount }).AsEnumerable()
            .GroupBy(e => e.InvoiceId!.Value).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
        return (from invoice in db.Invoices
                join supplier in db.Suppliers on invoice.SupplierId equals supplier.Id
                where id == null || invoice.Id == id
                orderby invoice.Date descending, invoice.Number
                select new { invoice.Id, supplier.Name, invoice.Number, invoice.Date, invoice.Total, invoice.Net, invoice.Tax })
            .AsEnumerable().Select(i => new InvoiceBalance(i.Id, i.Name, i.Number, i.Date,
                i.Net ?? i.Total - (i.Tax ?? 0m), purchases.GetValueOrDefault(i.Id),
                expenses.GetValueOrDefault(i.Id), i.Net is null && i.Tax is null)).ToArray();
    }

    internal static void CheckBalance(RistoManagerDbContext db, Guid id, decimal amount, Guid? except = null)
    {
        var balance = ReadBalances(db, id, except).SingleOrDefault()
            ?? throw new InvalidOperationException("Fattura non disponibile. Ricaricare i dati.");
        if (amount > balance.Remaining)
            throw new InvalidOperationException($"Importo eccessivo. Disponibile sulla fattura: {Math.Max(0, balance.Remaining):F2} €.");
    }

    public Task<IReadOnlyList<Expense>> ListAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        Task.Run<IReadOnlyList<Expense>>(() =>
        {
            using var db = factory.CreateDbContext();
            return db.Expenses.AsNoTracking().Where(e => e.Date >= from && e.Date <= to)
                .OrderByDescending(e => e.Date).ThenBy(e => e.Category).ThenBy(e => e.Description).ToArray();
        }, token);

    public Task<Expense> SaveAsync(Expense? original, ExpenseInput? input, CancellationToken token) => Task.Run(() =>
    {
        using var db = factory.CreateDbContext();
        using var transaction = db.Database.BeginTransaction();
        Expense expense;
        if (original is null)
        {
            ArgumentNullException.ThrowIfNull(input);
            expense = Expense.Create(input.Date, input.Category, input.Description, input.Amount, input.InvoiceId);
        }
        else
        {
            expense = db.Expenses.SingleOrDefault(e => e.Id == original.Id && e.Revision == original.Revision)
                ?? throw new InvalidOperationException("Spesa modificata da un altro operatore. Ricaricare i dati.");
            if (input is null) expense.Void();
            else expense.Edit(input.Date, input.Category, input.Description, input.Amount, input.InvoiceId);
        }

        if (!expense.IsVoided && expense.InvoiceId is Guid id)
        {
            CheckBalance(db, id, expense.Amount, original?.Id);
            var duplicates = db.Expenses.AsNoTracking().Where(e => e.InvoiceId == id && e.Id != expense.Id &&
                e.Date == expense.Date && !e.IsVoided).Select(e => new { e.Description, e.Amount });
            if (duplicates.AsEnumerable().Any(e => e.Amount == expense.Amount &&
                string.Equals(e.Description, expense.Description, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("La stessa spesa risulta già registrata su questa fattura.");
        }
        if (original is null) db.Expenses.Add(expense);
        token.ThrowIfCancellationRequested();
        db.SaveChanges();
        transaction.Commit();
        return expense;
    }, token);
}
