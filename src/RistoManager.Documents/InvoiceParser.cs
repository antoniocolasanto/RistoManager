using System.Text.RegularExpressions;
using RistoManager.Application.Management;

namespace RistoManager.Documents;

public static class InvoiceParser
{
    private const string Money = @"-?\d+(?:\.\d{3})*(?:,\d{1,4})?";
    private const string Unit = @"(?:kg|mg|gr?|ml|lt?|pz|pezzi|un|nr|conf)";
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(150);
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline;

    private static readonly Regex Product = new(
        $@"^(?<name>.{{1,500}}?)\s+(?:(?<qty>{Money})\s*(?<unit>{Unit})|(?<unit>{Unit})\s*(?<qty>{Money}))\s+(?<price>{Money})\s+(?<amount>{Money})(?:\s+(?<vat>\d{{1,2}}(?:,\d{{1,2}})?)\s*%?)?$",
        Options, Limit);

    public static InvoiceFields Parse(string text)
    {
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => Regex.Replace(line.Replace('€', ' ').Replace('|', ' '), @"\s+", " ", Options, Limit).Trim())
            .ToArray();
        var normalized = string.Join('\n', lines);
        string Field(string pattern) => Regex.Match(normalized, pattern, Options, Limit).Groups["v"].Value.Trim();
        string Amount(string label) => Field($@"^(?:{label})[ :]*(?:EUR *)?(?<v>{Money})(?: *EUR)?$");
        var rows = new List<InvoiceRow>();
        foreach (var line in lines.Where(l => l.Length <= 640))
        {
            var match = Product.Match(line);
            if (!match.Success) continue;
            var g = match.Groups;
            rows.Add(new InvoiceRow
            {
                Description = g["name"].Value, Quantity = g["qty"].Value, Unit = g["unit"].Value,
                UnitPrice = g["price"].Value, Amount = g["amount"].Value, VatRate = g["vat"].Value
            });
        }
        return new InvoiceFields(
            Field(@"^(?:fornitore|cedente(?:/prestatore)?|ragione sociale)[ :]+(?<v>.+)$"),
            Field(@"^(?:fattura(?: elettronica)?(?: +(?:numero|n[.°º]?))?|numero (?:documento|fattura))[ :#]+(?<v>(?=[\w./-]*\d)[\w./-]+)"),
            Field(@"\b(?:data(?: fattura| documento)?|del)[ :]+(?<v>\d{1,2}[/.-]\d{1,2}[/.-]\d{4}|\d{4}-\d{2}-\d{2})\b"),
            Field(@"\b(?:p\.? *iva|partita iva)[ :]+(?<v>(?:IT)?\d{11})\b"),
            Amount(@"(?:totale )?imponibile"), Amount(@"(?:totale )?(?:iva|imposta)"),
            Amount(@"totale(?: fattura| documento| da pagare)?|importo totale(?: documento)?"), rows);
    }
}
