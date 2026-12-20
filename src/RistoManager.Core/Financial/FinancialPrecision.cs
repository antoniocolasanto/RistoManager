namespace RistoManager.Core.Financial;

/// <summary>
/// Central precision policy: entered package prices keep four decimals, payable line amounts
/// use cents, recipe costs keep four decimals, and percentages keep two decimals.
/// All midpoint rounding uses AwayFromZero; suggested selling prices round upward to cents.
/// </summary>
public static class FinancialPrecision
{
    public const int PackagePriceScale = 4;
    public const int CurrencyScale = 2;
    public const int RecipeCostScale = 4;
    public const int PercentageScale = 2;

    public static decimal RoundPackagePrice(decimal value) =>
        Math.Round(value, PackagePriceScale, MidpointRounding.AwayFromZero);

    public static decimal RoundCurrency(decimal value) =>
        Math.Round(value, CurrencyScale, MidpointRounding.AwayFromZero);

    public static decimal RoundRecipeCost(decimal value) =>
        Math.Round(value, RecipeCostScale, MidpointRounding.AwayFromZero);

    public static decimal RoundPercentage(decimal value) =>
        Math.Round(value, PercentageScale, MidpointRounding.AwayFromZero);

    public static decimal RoundSuggestedPriceUp(decimal value)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Il prezzo suggerito non può essere negativo.");
        }

        return decimal.Ceiling(value * 100m) / 100m;
    }
}
