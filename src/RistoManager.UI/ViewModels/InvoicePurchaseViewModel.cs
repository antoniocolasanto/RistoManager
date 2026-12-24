using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;
using System.Globalization;

namespace RistoManager.UI.ViewModels;

public partial class InvoicePurchaseRow : ViewModelBase
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");
    public InvoiceLine Source { get; }
    public string Original => $"#{Source.Position}   {Source.Description}    ·    {Format(Source.Quantity)} {Source.Unit}    ·    " +
        $"Prezzo {Format(Source.UnitPrice)} €    ·    Importo {Format(Source.Amount)} €";
    public IReadOnlyList<MeasurementUnitOption> Units => MeasurementUnits.All;
    [ObservableProperty] private bool _included = true;
    [ObservableProperty] private Ingredient? _ingredient;
    [ObservableProperty] private string _count;
    [ObservableProperty] private string _content;
    [ObservableProperty] private MeasurementUnit? _unit;
    [ObservableProperty] private string _price;
    [ObservableProperty] private string _summary = "";

    public InvoicePurchaseRow(InvoiceLine line, IReadOnlyList<Ingredient> ingredients)
    {
        Source = line;
        _ingredient = InvoicePurchaseReview.Suggest(line, ingredients);
        _unit = InvoicePurchaseReview.IdentifyUnit(line.Unit);
        _count = Format(line.Quantity);
        _content = _unit.HasValue ? "1" : "";
        _price = Format(line.UnitPrice);
    }

    private static string Format(decimal? number) => number?.ToString("G29", Italian) ?? "";

    public MappedInvoiceLine Read()
    {
        decimal Required(string input, string name) => InvoiceReview.Number(input, name)
            ?? throw new InvalidOperationException($"Indicare {name}.");
        return new MappedInvoiceLine(Source.Position,
            Ingredient?.Id ?? throw new InvalidOperationException("Scegliere l'ingrediente."),
            Required(Count, "il numero di confezioni"), Required(Content, "il contenuto"),
            Unit ?? throw new InvalidOperationException("Scegliere l'unità di misura."),
            Required(Price, "il prezzo per confezione"));
    }
}

public partial class InvoicePurchaseViewModel : ViewModelBase
{
    private readonly InvoiceService _service;
    private readonly ILogger _logger;
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");
    public Invoice Invoice { get; }
    public bool Archived { get; }
    public string Title { get; }
    public string ActionLabel => Archived ? "Conferma acquisto" : "Salva fattura e acquisto";
    public IReadOnlyList<Ingredient> Ingredients { get; }
    public IReadOnlyList<InvoicePurchaseRow> Rows { get; }
    public Purchase? Saved { get; private set; }

    [ObservableProperty] private string _date;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _valid;
    [ObservableProperty] private bool _ready = true;

    public InvoicePurchaseViewModel(InvoiceService service, ILogger logger, Invoice invoice, bool archived,
        string supplier, IReadOnlyList<Ingredient> ingredients)
    {
        _service = service;
        _logger = logger;
        Invoice = invoice;
        Archived = archived;
        Title = $"{supplier}   ·   Fattura {invoice.Number} del {invoice.Date:dd/MM/yyyy}";
        _date = invoice.Date.ToString("dd/MM/yyyy", Italian);
        Ingredients = ingredients;
        Rows = invoice.Lines.OrderBy(l => l.Position).Select(l => new InvoicePurchaseRow(l, ingredients)).ToArray();
        foreach (var row in Rows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(InvoicePurchaseRow.Summary)) Refresh();
            };
        Refresh();
    }

    partial void OnDateChanged(string value) => Refresh();

    private InvoicePurchasePlan? Refresh()
    {
        Valid = false;
        Summary = "";
        Message = "";
        var selected = new List<MappedInvoiceLine>();
        foreach (var row in Rows)
        {
            row.Summary = row.Included ? "" : "Esclusa";
            if (!row.Included) continue;
            try
            {
                var mapped = row.Read();
                selected.Add(mapped);
                var quantity = mapped.Count * mapped.Content;
                row.Summary = $"{quantity.ToString("G29", Italian)} {MeasurementUnitConverter.GetSymbol(mapped.Unit)}";
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
            {
                row.Summary = "Da verificare";
                if (Message.Length == 0) Message = $"Riga {row.Source.Position}: {UserMessage(error)}";
            }
        }
        if (Message.Length > 0) return null;
        if (!DateOnly.TryParseExact(Date, "d/M/yyyy", Italian, DateTimeStyles.None, out var date))
        {
            Message = "Indicare una data di acquisto valida (gg/mm/aaaa).";
            return null;
        }
        try
        {
            var plan = new InvoicePurchasePlan(date, selected);
            var preview = InvoicePurchaseReview.Build(Invoice, plan, Ingredients);
            var included = Rows.Where(r => r.Included).ToArray();
            foreach (var item in preview.Items)
                included[item.LineNumber - 1].Summary += $"   ·   {item.LineTotal.ToString("F2", Italian)} €";
            Summary = $"Acquisto: {preview.Total.ToString("F2", Italian)} €    ·    Righe incluse: {included.Length} di {Rows.Count}";
            if (Invoice.Net is decimal net) Summary += $"    ·    Imponibile fattura: {net.ToString("F2", Italian)} €";
            var warnings = new List<string>();
            if (included.Length < Rows.Count)
                warnings.Add("Le righe escluse resteranno solo in fattura. Non sarà possibile importarle in un secondo acquisto.");
            if (Invoice.Net is decimal taxable && taxable > preview.Total)
                warnings.Add($"Differenza rispetto all'imponibile: {(taxable - preview.Total).ToString("F2", Italian)} €.");
            if (included.Any(r => r.Source.Amount is null && (r.Source.Quantity is null || r.Source.UnitPrice is null)))
                warnings.Add("Per alcune righe manca un importo di confronto. Controlla il documento originale.");
            Message = warnings.Count > 0 ? string.Join(" ", warnings)
                : "Controlla le associazioni e gli importi prima di aggiornare lo storico prezzi.";
            Valid = true;
            return plan;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        {
            Message = error is OverflowException ? "Controllare le quantità e i prezzi." : UserMessage(error);
            return null;
        }
    }

    public async Task<bool> ConfirmAsync()
    {
        if (!Ready || Saved is not null || Refresh() is not { } plan) return false;
        Ready = false;
        try
        {
            Saved = await _service.ConfirmPurchaseAsync(Invoice, Archived, plan, confirmed: true);
            return true;
        }
        catch (Exception error)
        {
            _logger.LogWarning("Importazione acquisto non riuscita ({ErrorType})", error.GetType().Name);
            Message = error is ArgumentException or InvalidOperationException
                ? UserMessage(error) : "Acquisto non registrato. Verificare i dati e riprovare.";
            return false;
        }
        finally { Ready = true; }
    }
}
