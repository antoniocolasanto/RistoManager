using RistoManager.Core.Financial;

namespace RistoManager.Core.Domain;

/// <summary>Cost not already covered by purchase lines. Invoice is supporting evidence only.</summary>
public sealed class Expense
{
    private Expense() { }
    public Guid Id { get; private set; }
    public DateOnly Date { get; private set; }
    public string Category { get; private set; } = "";
    public string Description { get; private set; } = "";
    public decimal Amount { get; private set; }
    public Guid? InvoiceId { get; private set; }
    public bool IsVoided { get; private set; }
    public int Revision { get; private set; }

    public static Expense Create(DateOnly date, string category, string description, decimal amount, Guid? invoiceId = null)
    {
        var expense = new Expense { Id = Guid.NewGuid() };
        expense.Edit(date, category, description, amount, invoiceId);
        return expense;
    }

    public void Edit(DateOnly date, string category, string description, decimal amount, Guid? invoiceId)
    {
        if (IsVoided) throw new InvalidOperationException("La spesa è già annullata.");
        if (date == default || invoiceId == Guid.Empty)
            throw new ArgumentException("Verificare data e fattura.");
        if (string.IsNullOrWhiteSpace(category) || category.Trim().Length > 80)
            throw new ArgumentException("Inserire una categoria da 1 a 80 caratteri.");
        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length > 300)
            throw new ArgumentException("Inserire una descrizione da 1 a 300 caratteri.");
        var rounded = FinancialPrecision.RoundCurrency(amount);
        if (rounded <= 0) throw new ArgumentException("L'importo deve essere positivo dopo l'arrotondamento ai centesimi.");
        Date = date;
        Category = category.Trim();
        Description = description.Trim();
        Amount = rounded;
        InvoiceId = invoiceId;
        Revision++;
    }

    public void Void()
    {
        if (IsVoided) throw new InvalidOperationException("La spesa è già annullata.");
        IsVoided = true;
        Revision++;
    }
}
