using RistoManager.Core.Domain;
using Xunit;

namespace RistoManager.UnitTests;

public sealed class ExpenseTests
{
    [Fact]
    public void InvalidEditCannotChangeAmountOrRevision()
    {
        var date = new DateOnly(2026, 3, 10);
        var item = Expense.Create(date, " Utenze ", " Luce ", 2.005m);
        Assert.Equal("Utenze", item.Category);
        Assert.Equal("Luce", item.Description);
        Assert.Throws<ArgumentException>(() => item.Edit(date, "Altro", "Gas", 0.004m, null));
        Assert.Throws<ArgumentException>(() => item.Edit(date, " ", "Gas", 3, null));
        Assert.Throws<ArgumentException>(() => item.Edit(date, "Altro", " ", 3, null));
        Assert.Equal(2.01m, item.Amount);
        Assert.Equal(1, item.Revision);
    }

    [Fact]
    public void VoidIsFinalAndRetainsDocument()
    {
        var date = new DateOnly(2026, 3, 10);
        var id = Guid.NewGuid();
        var item = Expense.Create(date, "Trasporti", "Consegna", 3, id);
        item.Void();
        Assert.Throws<InvalidOperationException>(item.Void);
        Assert.Throws<InvalidOperationException>(() => item.Edit(date, "Altro", "Test", 4, null));
        Assert.Equal(id, item.InvoiceId);
        Assert.True(item.IsVoided);
    }
}
