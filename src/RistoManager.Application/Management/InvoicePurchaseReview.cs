using RistoManager.Core.Domain;
using RistoManager.Core.Financial;
using RistoManager.Core.Units;

namespace RistoManager.Application.Management;

public sealed record MappedInvoiceLine(int Position, Guid IngredientId, decimal Count,
    decimal Content, MeasurementUnit Unit, decimal UnitPrice);

public sealed record InvoicePurchasePlan(DateOnly Date, IReadOnlyList<MappedInvoiceLine> Lines);

/// <summary>Same checks for preview and transactional creation. Invoice amounts exclude VAT.</summary>
public static class InvoicePurchaseReview
{
    public static MeasurementUnit? IdentifyUnit(string? unit) => unit?.Trim().TrimEnd('.').ToLowerInvariant() switch
    {
        "mg" or "milligrammi" => MeasurementUnit.Milligram,
        "g" or "gr" or "grammi" => MeasurementUnit.Gram,
        "kg" or "kgm" or "chilogrammi" => MeasurementUnit.Kilogram,
        "ml" or "millilitri" => MeasurementUnit.Milliliter,
        "l" or "lt" or "litri" => MeasurementUnit.Liter,
        "pz" or "pezzi" or "pezzo" => MeasurementUnit.Piece,
        "un" or "unità" or "nr" => MeasurementUnit.Unit,
        _ => null
    };

    public static Ingredient? Suggest(InvoiceLine line, IEnumerable<Ingredient> ingredients)
    {
        var matches = ingredients.Where(i => !i.IsArchived &&
            string.Equals(i.Name, line.Description.Trim(), StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches.Length != 1) return null;
        return IdentifyUnit(line.Unit) is MeasurementUnit unit &&
            MeasurementUnitConverter.GetFamily(unit) != MeasurementUnitConverter.GetFamily(matches[0].BaseUnit)
            ? null : matches[0];
    }

    public static void CheckInvoice(Invoice invoice)
    {
        if (invoice.Purchases.Count != 0)
            throw new InvalidOperationException("La fattura ha già acquisti collegati. Non è possibile crearne un altro.");
        if (invoice.Lines.Count == 0)
            throw new InvalidOperationException("Aggiungere almeno una riga di prodotto alla fattura prima di importare.");
    }

    public static Purchase Build(Invoice invoice, InvoicePurchasePlan plan, IEnumerable<Ingredient> ingredients)
    {
        CheckInvoice(invoice);
        if (plan.Date == default || plan.Lines.Count == 0)
            throw new InvalidOperationException("Indicare la data di acquisto e includere almeno una riga.");
        var sources = invoice.Lines.ToDictionary(l => l.Position);
        var active = ingredients.Where(i => !i.IsArchived).ToDictionary(i => i.Id);
        var drafts = new List<PurchaseLineDraft>();
        foreach (var row in plan.Lines.OrderBy(r => r.Position))
        {
            if (!sources.Remove(row.Position, out var source))
                throw new InvalidOperationException($"Riga {row.Position} assente o selezionata più volte.");
            if (!active.TryGetValue(row.IngredientId, out var ingredient))
                throw new InvalidOperationException($"Riga {row.Position}: selezionare un ingrediente attivo.");
            if (row.Count <= 0 || row.Content <= 0 || row.UnitPrice < 0)
                throw new InvalidOperationException($"Riga {row.Position}: controllare quantità, contenuto e prezzo.");
            if (MeasurementUnitConverter.GetFamily(row.Unit) != MeasurementUnitConverter.GetFamily(ingredient.BaseUnit))
                throw new InvalidOperationException($"Riga {row.Position}: unità incompatibile con {ingredient.Name}.");

            // A count on a supplier document may refer to packages. Never infer their weight or volume.
            var sourceUnit = IdentifyUnit(source.Unit);
            if (sourceUnit is MeasurementUnit unit && MeasurementUnitConverter.GetFamily(unit) != MeasurementFamily.Count)
            {
                if (MeasurementUnitConverter.GetFamily(unit) != MeasurementUnitConverter.GetFamily(row.Unit) ||
                    source.Quantity is decimal qty && MeasurementUnitConverter.ToFamilyBase(qty, unit)
                    != MeasurementUnitConverter.ToFamilyBase(row.Content * row.Count, row.Unit))
                    throw new InvalidOperationException($"Riga {row.Position}: la quantità complessiva non coincide con la fattura.");
            }
            else if (source.Quantity is decimal packages && packages != row.Count)
                throw new InvalidOperationException($"Riga {row.Position}: verificare il numero di confezioni fatturate.");

            var expected = source.Amount ?? (source.Quantity is decimal q && source.UnitPrice is decimal p
                ? FinancialPrecision.RoundCurrency(q * p) : (decimal?)null);
            var cost = FinancialPrecision.RoundCurrency(row.Count * FinancialPrecision.RoundPackagePrice(row.UnitPrice));
            if (expected is decimal amount && cost != amount)
                throw new InvalidOperationException($"Riga {row.Position}: il costo deve corrispondere a {amount:0.00} €.");
            drafts.Add(new PurchaseLineDraft(ingredient.Id, ingredient.Name, ingredient.BaseUnit,
                row.Count, row.Content, row.Unit, row.UnitPrice));
        }

        var positions = string.Join(", ", plan.Lines.Select(r => r.Position).Order());
        var purchase = Purchase.Create(invoice.SupplierId, plan.Date, invoice.Number,
            $"Fattura del {invoice.Date:dd/MM/yyyy}. Righe importate: {positions}", drafts);
        if (purchase.Total > (invoice.Net ?? invoice.Total - (invoice.Tax ?? 0m)))
            throw new InvalidOperationException("Il costo selezionato supera l'importo disponibile in fattura.");
        return purchase;
    }
}
