using RistoManager.Core.Domain;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RistoManager.Application.Management;

public static class InvoiceReview
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    public static Invoice Prepare(Guid supplierId, InvoiceFields fields, IEnumerable<Guid> purchases,
        InvoiceImport? attachment = null)
    {
        if (!DateOnly.TryParseExact(fields.Date.Trim(), ["d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "yyyy-MM-dd"],
            Italian, DateTimeStyles.None, out var date))
            throw new ArgumentException("Indicare una data valida nel formato gg/mm/aaaa.");

        var lines = fields.Rows.Select((r, i) => new InvoiceLine(r.Description,
            Number(r.Quantity, $"quantità riga {i + 1}"), r.Unit,
            Number(r.UnitPrice, $"prezzo riga {i + 1}"), Number(r.Amount, $"importo riga {i + 1}"),
            Number(r.VatRate, $"IVA riga {i + 1}")));
        return Invoice.Create(supplierId, fields.Number, date, fields.VatNumber, Number(fields.Net, "imponibile"),
            Number(fields.Tax, "IVA"), Number(fields.Total, "totale") ?? throw new ArgumentException("Indicare il totale."),
            lines, purchases, attachment?.FileName, attachment?.Bytes, attachment?.Text);
    }

    private static decimal? Number(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (!Regex.IsMatch(text, @"^-?(?:\d+(?:,\d+)?|\d{1,3}(?:\.\d{3})+,\d+)$", RegexOptions.NonBacktracking)
            || !decimal.TryParse(text, NumberStyles.Number, Italian, out var amount))
            throw new ArgumentException($"Valore non valido per {field}. Usare la virgola per i decimali.");
        return amount;
    }
}
