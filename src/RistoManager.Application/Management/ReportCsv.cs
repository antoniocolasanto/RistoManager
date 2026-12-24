using System.Globalization;
using System.Text;

namespace RistoManager.Application.Management;

internal static class ReportCsv
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    private static string Cell(object? value)
    {
        if (value is DateOnly date) return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (value is not string text) return Convert.ToString(value, Italian) ?? "";
        if (text.TrimStart() is [ '=' or '+' or '-' or '@', .. ]) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    public static string Format(CostReport report)
    {
        var csv = new StringBuilder();
        void Row(params object?[] fields) => csv.AppendLine(string.Join(";", fields.Select(Cell)));
        Row("Dal", "Al", "Acquisti €", "Altre spese €", "Costi registrati €");
        Row(report.From, report.To, report.PurchaseTotal, report.ExpenseTotal, report.Total);
        Row();
        Row("Mese", "Acquisti €", "Altre spese €", "Totale €");
        foreach (var m in report.Months) Row(m.Month.ToString("yyyy-MM"), m.Purchases, m.Expenses, m.Total);
        Row();
        Row("Categoria", "Registrazioni", "Totale €");
        foreach (var c in report.Categories) Row(c.Category, c.Count, c.Total);
        Row();
        Row("Data spesa", "Categoria", "Descrizione", "Importo €", "ID fattura");
        foreach (var e in report.Expenses) Row(e.Date, e.Category, e.Description, e.Amount, e.InvoiceId);
        Row();
        Row("Data acquisto", "Fornitore", "Documento", "Ingrediente", "Unità", "Prezzo €/unità", "Importo riga €", "ID acquisto");
        foreach (var p in report.Purchases)
            Row(p.Date, p.Supplier, p.Reference, p.Ingredient, p.Unit, p.UnitPrice, p.Item.LineTotal, p.Item.PurchaseId);
        Row();
        Row("Ingrediente", "Unità", "Data base", "Base €", "Ultima data", "Ultimo €", "Variazione %");
        foreach (var c in report.Changes) Row(c.Ingredient, c.Unit, c.BaseDate, c.BasePrice, c.Date, c.Price, c.Percent);
        Row();
        Row("Ingrediente", "Fornitore", "Data", "Unità", "Prezzo €", "Differenza dal minimo €", "N. fornitori");
        foreach (var s in report.Suppliers)
            Row(s.Ingredient, s.Supplier, s.Date, s.Unit, s.Price, s.Difference, s.Suppliers);
        Row();
        Row("Piatto", "Prezzo attuale €", "Costo porzione a fine periodo €", "Food cost %", "Margine ingredienti €", "Stato");
        foreach (var d in report.Dishes) Row(d.Dish, d.Price, d.Cost, d.FoodCost, d.Margin, d.Status);
        return csv.ToString();
    }
}
