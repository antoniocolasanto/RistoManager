using RistoManager.Core.Financial;
using System.Globalization;

namespace RistoManager.Application.Management;

public interface ILocalAssistant
{
    Task<IReadOnlyList<string>> ModelsAsync(CancellationToken token);
    Task<string> ExplainAsync(string model, AssistantBrief brief, CancellationToken token);
}

public sealed class AssistantUnavailableException(string message) : Exception(message);

public sealed record AssistantBrief(string Question, DateOnly From, DateOnly To, IReadOnlyList<string> Facts)
{
    public string Preview => $"{From:dd/MM/yyyy} – {To:dd/MM/yyyy}\n{Question}\n\n" + string.Join("\n", Facts);
}

public sealed class AssistantService(ReportService reports, ILocalAssistant assistant)
{
    public Task<IReadOnlyList<string>> ModelsAsync(CancellationToken token) => assistant.ModelsAsync(token);

    public Task<string> ExplainAsync(string model, AssistantBrief brief, CancellationToken token)
        => assistant.ExplainAsync(model, brief, token);

    public async Task<AssistantBrief> PrepareAsync(string question, DateOnly from, DateOnly to, CancellationToken token)
    {
        question = question.Trim();
        if (question.Length is 0 or > 400) throw new ArgumentException("Scrivi una domanda di massimo 400 caratteri.");
        if (to < from || to.DayNumber - from.DayNumber >= 366)
            throw new ArgumentException("Scegli un intervallo da 1 a 366 giorni.");
        var report = await reports.LoadAsync(from, to, token).ConfigureAwait(false);
        var facts = new List<string>();
        var italian = CultureInfo.GetCultureInfo("it-IT");
        bool Has(params string[] words) => words.Any(w => question.Contains(w, StringComparison.OrdinalIgnoreCase));
        string Euro(decimal amount) => amount.ToString("0.00######", italian) + " €";
        string Percent(decimal amount) => amount.ToString("0.##", italian) + "%";
        string Label(string name) => string.Join(" ", name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string Delta(decimal now, decimal previous) => previous == 0 ? "variazione non determinabile" :
            Percent(FinancialPrecision.RoundPercentage((now - previous) / previous * 100m));

        // Send only selected projections. Never serialize entities, document references or free-text notes.
        void Section(string title, IEnumerable<string> rows)
        {
            var entries = rows.Take(7).ToArray();
            facts.Add($"{title} ({(entries.Length > 6 ? "prime 6 voci" : entries.Length.ToString())})");
            facts.AddRange(entries.Take(6).Select(r => "• " + r));
        }

        if (Has("spes", "uscite", "affitto", "utenze", "categoria"))
        {
            facts.Add($"Altre spese attive: {Euro(report.ExpenseTotal)}. Acquisti esclusi.");
            var days = to.DayNumber - from.DayNumber + 1;
            if (from.DayNumber >= days)
            {
                var previous = await reports.LoadAsync(from.AddDays(-days), from.AddDays(-1), token).ConfigureAwait(false);
                facts.Add($"Periodo precedente {previous.From:dd/MM/yyyy} – {previous.To:dd/MM/yyyy}: " +
                    $"{Euro(previous.ExpenseTotal)}, {Delta(report.ExpenseTotal, previous.ExpenseTotal)}.");
            }
            Section("Categorie per importo", report.Categories.OrderByDescending(c => Has(c.Category))
                .Select(c => $"{Label(c.Category)}: {Euro(c.Total)}"));
        }
        else if (Has("fornitor", "convenien", "economico"))
        {
            facts.Add("Ultimi prezzi del periodo. Confronto solo tra fornitori dello stesso ingrediente.");
            var groups = report.Suppliers.Where(s => s.Suppliers > 1).GroupBy(s => s.IngredientId)
                .OrderByDescending(g => Has(g.First().Ingredient));
            Section("Prezzo minimo e seconda offerta", groups.Select(group =>
            {
                var pair = group.OrderBy(s => s.Price).Take(2).ToArray();
                return $"{Label(pair[0].Ingredient)}: " + string.Join(" / ", pair.Select(s =>
                    $"{Label(s.Supplier)} {Euro(s.Price)}/{s.Unit} ({s.Date:dd/MM})"));
            }));
        }
        else if (Has("food cost", "foodcost", "piatt", "margin", "menu", "ricett") && !Has("sostitu", "alternativ"))
        {
            facts.Add("Prezzi di vendita correnti, ricette e costi a fine periodo. Margine sui soli ingredienti.");
            Section("Menu per food cost decrescente", report.Dishes.OrderByDescending(d => Has(d.Dish))
                .Select(d => d is { Cost: decimal cost, FoodCost: decimal food, Margin: decimal margin }
                    ? $"{Label(d.Dish)}: vendita {Euro(d.Price)}, costo {Euro(cost)}, food cost {Percent(food)}, margine {Euro(margin)}"
                    : $"{Label(d.Dish)}: costo non determinabile"));
        }
        else if (Has("ingredient", "rincar", "aument", "prezz", "sostitu", "alternativ", "diminuit"))
        {
            facts.Add("Prezzi rispetto all’ultimo prima del periodo o al primo del periodo.");
            if (Has("sostitu", "alternativ"))
                facts.Add("Nessuna equivalenza gastronomica o risparmio verificato. Valutare anche gli allergeni.");
            var changes = report.Changes.AsEnumerable();
            if (Has("rincar", "aument")) changes = changes.Where(c => c.Percent > 0);
            if (Has("diminuit")) changes = changes.Where(c => c.Percent < 0).OrderBy(c => c.Percent);
            Section("Prezzi per ingrediente", changes.OrderByDescending(c => Has(c.Ingredient)).Select(c =>
                $"{Label(c.Ingredient)}: {Euro(c.Price)}/{c.Unit} al {c.Date:dd/MM/yyyy}, " +
                (c.Percent is decimal percent ? $"{Percent(percent)} rispetto al {c.BaseDate:dd/MM/yyyy}" : "variazione non determinabile")));
        }
        else
        {
            facts.Add($"Costi registrati: {Euro(report.Total)}. Acquisti: {Euro(report.PurchaseTotal)} ({report.PurchaseCount} registrazioni).");
            facts.Add($"Altre spese: {Euro(report.ExpenseTotal)}. Nessun dato su vendite o utile.");
            Section("Acquisti per mese", report.Months.Reverse().Select(m => $"{m.Month:MM/yyyy}: {Euro(m.Purchases)}"));
        }
        token.ThrowIfCancellationRequested();
        return new AssistantBrief(question, from, to, facts.AsReadOnly());
    }
}
