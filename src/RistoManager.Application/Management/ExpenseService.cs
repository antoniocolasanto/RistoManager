using RistoManager.Core.Domain;

namespace RistoManager.Application.Management;

public sealed record ExpenseInput(DateOnly Date, string Category, string Description, decimal Amount, Guid? InvoiceId = null);
public sealed record InvoiceBalance(Guid Id, string Supplier, string Number, DateOnly Date,
    decimal Limit, decimal Purchased, decimal Expenses, bool GrossOnly)
{
    public decimal Remaining => Limit - Purchased - Expenses;
    public string Label => $"{Supplier} · {Number} del {Date:dd/MM/yyyy}";
}

public interface IExpenseStore
{
    Task<IReadOnlyList<InvoiceBalance>> BalancesAsync(CancellationToken token);
    Task<IReadOnlyList<Expense>> ListAsync(DateOnly from, DateOnly to, CancellationToken token);
    Task<Expense> SaveAsync(Expense? original, ExpenseInput? input, CancellationToken token);
}

public sealed class ExpenseService(IExpenseStore store)
{
    public Task<IReadOnlyList<InvoiceBalance>> BalancesAsync(CancellationToken token = default)
        => store.BalancesAsync(token);

    public Task<IReadOnlyList<Expense>> ListAsync(DateOnly from, DateOnly to, CancellationToken token = default)
    {
        if (from > to) throw new ArgumentException("La data iniziale deve precedere o coincidere con quella finale.");
        return store.ListAsync(from, to, token);
    }

    public Task<Expense> SaveAsync(ExpenseInput input, Expense? original = null, CancellationToken token = default)
        => store.SaveAsync(original, input ?? throw new ArgumentNullException(nameof(input)), token);

    public Task<Expense> VoidAsync(Expense original, CancellationToken token = default)
        => store.SaveAsync(original ?? throw new ArgumentNullException(nameof(original)), null, token);
}
