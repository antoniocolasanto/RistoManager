using RistoManager.Core.Domain;
using RistoManager.Core.Financial;
using RistoManager.Core.Units;

namespace RistoManager.Application.Management;

public sealed record PurchaseObservation(DateOnly Date, DateTimeOffset Created, Guid SupplierId,
    string Supplier, string? Reference, PurchaseItem Item)
{
    public string Ingredient => Item.IngredientNameAtPurchase;
    public string Unit => MeasurementUnitConverter.GetFamily(Item.PackageContentUnit) switch
    {
        MeasurementFamily.Mass => "kg",
        MeasurementFamily.Volume => "l",
        _ => "pz"
    };
    public decimal UnitPrice => Item.PricePerFamilyBaseUnit * (Unit == "pz" ? 1m : 1000m);
}

public sealed record ReportData(IReadOnlyList<PurchaseObservation> Observations, IReadOnlyList<Expense> Expenses,
    IReadOnlyList<MenuDish> Menu, IReadOnlyList<RecipeVersion> Versions);

public interface IReportStore
{
    Task<ReportData> ReadAsync(DateOnly from, DateOnly to, CancellationToken token);
    Task ExportAsync(string path, string csv, CancellationToken token);
}

public sealed record MonthlyCost(DateOnly Month, decimal Purchases, decimal Expenses)
{
    public decimal Total => Purchases + Expenses;
}
public sealed record CategoryCost(string Category, decimal Total, int Count);
public sealed record PriceChange(string Ingredient, string Unit, DateOnly? BaseDate, decimal? BasePrice,
    DateOnly Date, decimal Price, decimal? Percent);
public sealed record SupplierPrice(Guid IngredientId, string Ingredient, string Supplier, DateOnly Date, string Unit,
    decimal Price, decimal? Difference, int Suppliers);
public sealed record DishCost(string Dish, decimal Price, decimal? Cost, decimal? FoodCost, decimal? Margin, string Status);
public sealed record CostReport(DateOnly From, DateOnly To, IReadOnlyList<MonthlyCost> Months,
    IReadOnlyList<CategoryCost> Categories, IReadOnlyList<PurchaseObservation> Purchases,
    IReadOnlyList<Expense> Expenses, IReadOnlyList<PriceChange> Changes,
    IReadOnlyList<SupplierPrice> Suppliers, IReadOnlyList<DishCost> Dishes)
{
    public decimal PurchaseTotal => Months.Sum(m => m.Purchases);
    public decimal ExpenseTotal => Months.Sum(m => m.Expenses);
    public decimal Total => PurchaseTotal + ExpenseTotal;
    public int PurchaseCount => Purchases.Select(p => p.Item.PurchaseId).Distinct().Count();
    public int RiseCount => Changes.Count(c => c.Percent > 0);
    public int ComparableCount => Changes.Count(c => c.Percent.HasValue);
}

public sealed class ReportService(IReportStore store)
{
    public async Task<CostReport> LoadAsync(DateOnly from, DateOnly to, CancellationToken token = default)
    {
        if (from > to) throw new ArgumentException("La data iniziale deve precedere o coincidere con quella finale.");
        var data = await store.ReadAsync(from, to, token).ConfigureAwait(false);
        return Calculate(data, from, to, token);
    }

    public Task ExportAsync(CostReport report, string path, CancellationToken token = default) =>
        Task.Run(() => store.ExportAsync(path, ReportCsv.Format(report), token), token);

    private static CostReport Calculate(ReportData data, DateOnly from, DateOnly to, CancellationToken token)
    {
        var all = data.Observations.Where(p => p.Date <= to).OrderByDescending(p => p.Date)
            .ThenByDescending(p => p.Created).ThenByDescending(p => p.Item.RecordedAtUtc)
            .ThenByDescending(p => p.Item.LineNumber).ThenByDescending(p => p.Item.PurchaseId).ToArray();
        var purchases = all.Where(p => p.Date >= from).ToArray();
        var expenses = data.Expenses.Where(e => !e.IsVoided && e.Date >= from && e.Date <= to).ToArray();
        var categories = expenses.GroupBy(e => e.Category, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CategoryCost(g.Key, g.Sum(e => e.Amount), g.Count()))
            .OrderByDescending(c => c.Total).ThenBy(c => c.Category).ToArray();
        var months = purchases.Select(p => (p.Date, Purchase: p.Item.LineTotal, Expense: 0m))
            .Concat(expenses.Select(e => (e.Date, Purchase: 0m, Expense: e.Amount)))
            .GroupBy(x => new DateOnly(x.Date.Year, x.Date.Month, 1))
            .Select(g => new MonthlyCost(g.Key, g.Sum(m => m.Purchase), g.Sum(m => m.Expense)))
            .OrderBy(m => m.Month).ToArray();

        var changes = new List<PriceChange>();
        var suppliers = new List<SupplierPrice>();
        var prices = new Dictionary<Guid, decimal>();
        foreach (var group in all.GroupBy(p => p.Item.IngredientId))
        {
            token.ThrowIfCancellationRequested();
            var latest = group.First();
            prices[group.Key] = latest.Item.PricePerFamilyBaseUnit;
            if (latest.Date < from) continue;

            // Prefer a price known before the period. Otherwise compare two distinct events in the period.
            var baseline = group.FirstOrDefault(p => p.Date < from) ?? group.Skip(1).LastOrDefault();
            decimal? percent = baseline is { UnitPrice: > 0 }
                ? FinancialPrecision.RoundPercentage((latest.UnitPrice - baseline.UnitPrice) / baseline.UnitPrice * 100m)
                : null;
            changes.Add(new(latest.Ingredient, latest.Unit, baseline?.Date, baseline?.UnitPrice,
                latest.Date, latest.UnitPrice, percent));

            var offers = group.Where(p => p.Date >= from).DistinctBy(p => p.SupplierId).OrderBy(p => p.UnitPrice).ToArray();
            foreach (var offer in offers)
                suppliers.Add(new(group.Key, latest.Ingredient, offer.Supplier, offer.Date, offer.Unit,
                    offer.UnitPrice, offers.Length > 1 ? offer.UnitPrice - offers[0].UnitPrice : null, offers.Length));
        }

        var versions = data.Versions.Where(v => v.EffectiveFrom <= to).GroupBy(v => v.RecipeId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.EffectiveFrom).ThenByDescending(v => v.VersionNumber).First());
        var dishes = new List<DishCost>();
        foreach (var dish in data.Menu.Where(d => !d.IsArchived))
        {
            token.ThrowIfCancellationRequested();
            if (!versions.TryGetValue(dish.RecipeId, out var version))
            {
                dishes.Add(new(dish.Name, dish.Price, null, null, null, "Nessuna versione alla data"));
                continue;
            }

            var result = MenuCostCalculator.Calculate(version, to, prices, dish.Price);
            var status = result.MissingPriceIngredients.Count > 0
                ? "Prezzi mancanti: " + string.Join(", ", result.MissingPriceIngredients) : $"Ricetta v{version.VersionNumber}";
            dishes.Add(new(dish.Name, dish.Price, result.CostPerServing, result.FoodCostPercent,
                result.IngredientGrossMarginPerServing, status));
        }
        return new CostReport(from, to, months, categories, purchases, expenses,
            changes.OrderByDescending(c => c.Percent).ThenBy(c => c.Ingredient).ToArray(),
            suppliers.OrderBy(s => s.Ingredient).ThenBy(s => s.Price).ToArray(),
            dishes.OrderByDescending(d => d.FoodCost).ThenBy(d => d.Dish).ToArray());
    }
}
