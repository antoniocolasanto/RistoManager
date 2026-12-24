using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;

namespace RistoManager.UnitTests;

public sealed class InvoicePurchaseReviewTests
{
    private static Ingredient Flour() => Ingredient.Create("Farina", null, null, MeasurementUnit.Gram, null);

    private static Invoice Bill(string unit) => Invoice.Create(Guid.NewGuid(), "123", new DateOnly(2026, 12, 23),
        null, 10, 1, 11, [new InvoiceLine("FARINA", 2, unit, 5, 10, 10)], []);

    [Fact]
    public void SuggestOnlyUniqueActiveCompatibleNames()
    {
        var line = Bill("KG").Lines.Single();
        var flour = Flour();
        var other = Flour();
        Assert.Null(InvoicePurchaseReview.Suggest(line, [flour, other]));
        other.Archive();
        Assert.Same(flour, InvoicePurchaseReview.Suggest(line, [flour, other]));
        Assert.Null(InvoicePurchaseReview.Suggest(line with { Unit = "L" }, [flour]));
        Assert.Null(InvoicePurchaseReview.Suggest(line with { Description = "Farina 00" }, [flour]));
        Assert.Null(InvoicePurchaseReview.IdentifyUnit("conf."));
    }

    [Fact]
    public void PacksUseExplicitContentsAndNetPrice()
    {
        var flour = Flour();
        var invoice = Bill("conf.");
        var mapping = new MappedInvoiceLine(1, flour.Id, 2, 500, MeasurementUnit.Gram, 5);
        var result = InvoicePurchaseReview.Build(invoice, new(invoice.Date, [mapping]), [flour]);
        Assert.Equal(10, result.Total);
        Assert.Equal(0.01m, result.Items.Single().PricePerFamilyBaseUnit);
        Assert.Equal(11, invoice.Total);
        Assert.Empty(invoice.Purchases);
    }

    [Fact]
    public void RejectsInconsistentQuantitiesPricesMissingAndRepeatedRows()
    {
        var flour = Flour();
        var invoice = Bill("kg");
        var row = new MappedInvoiceLine(1, flour.Id, 2, 1000, MeasurementUnit.Gram, 5);
        Purchase Build(params MappedInvoiceLine[] rows) =>
            InvoicePurchaseReview.Build(invoice, new(invoice.Date, rows), [flour]);
        Assert.Equal(10, Build(row).Total);
        Assert.Throws<InvalidOperationException>(() => Build());
        Assert.Throws<InvalidOperationException>(() => Build(row, row));
        Assert.Throws<InvalidOperationException>(() => Build(row with { Position = 3 }));
        Assert.Throws<InvalidOperationException>(() => Build(row with { Content = 1 }));
        Assert.Throws<InvalidOperationException>(() => Build(row with { Unit = MeasurementUnit.Liter }));
        Assert.Throws<InvalidOperationException>(() => Build(row with { UnitPrice = 5.5m }));
        flour.Archive();
        Assert.Throws<InvalidOperationException>(() => Build(row));
    }
}
