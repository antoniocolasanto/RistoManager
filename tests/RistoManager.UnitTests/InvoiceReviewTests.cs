using RistoManager.Application.Management;

namespace RistoManager.UnitTests;

public sealed class InvoiceReviewTests
{
    private static InvoiceFields Example => new("Test", "45", "23/12/2026", "", "1.000,00", "100,00", "1.100,00",
        [new InvoiceRow { Description = "Farina", Quantity = "2,5", Unit = "kg", UnitPrice = "1,23455", Amount = "3,085" }]);

    [Fact]
    public void ReviewPreservesQuantitiesAndRoundsCurrencyAndUnitPricesSeparately()
    {
        var invoice = InvoiceReview.Prepare(Guid.NewGuid(), Example, []);
        Assert.Equal(1100m, invoice.Total);
        Assert.Equal(new DateOnly(2026, 12, 23), invoice.Date);
        var row = Assert.Single(invoice.Lines);
        Assert.Equal(2.5m, row.Quantity);
        Assert.Equal(1.2346m, row.UnitPrice);
        Assert.Equal(3.09m, row.Amount);
        Assert.Null(invoice.Original);
    }

    [Theory]
    [InlineData("12.34")]
    [InlineData("1.234")]
    [InlineData("11O0,00")]
    [InlineData("")]
    [InlineData("-1")]
    public void InvalidTotalIsNotSilentlyReinterpreted(string total)
    {
        var fields = Example with { Total = total, Net = "", Tax = "" };
        Assert.Throws<ArgumentException>(() => InvoiceReview.Prepare(Guid.NewGuid(), fields, []));
    }

    [Fact]
    public void InvalidDateOrMismatchedTaxRequiresManualReview()
    {
        Assert.Throws<ArgumentException>(() => InvoiceReview.Prepare(Guid.NewGuid(), Example with { Date = "31/02/2026" }, []));
        Assert.Throws<ArgumentException>(() => InvoiceReview.Prepare(Guid.NewGuid(), Example with { Tax = "99,99" }, []));
    }
}
