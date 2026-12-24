using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using System.Collections.ObjectModel;
using System.IO;

namespace RistoManager.UI.ViewModels;

public sealed class PurchaseChoice(PurchaseOption purchase)
{
    public Guid Id => purchase.Id;
    public string Label => $"{purchase.Date:dd/MM/yyyy}   {purchase.Reference ?? "Senza riferimento"}   {purchase.Total:F2} €";
    public bool Chosen { get; set; }
}

public partial class InvoicesViewModel(InvoiceService invoices, InventoryManagementService inventory,
    IInvoiceReader reader, ILogger<InvoicesViewModel> logger) : ViewModelBase
{
    private CancellationTokenSource? _reading;
    private InvoiceImport? _attachment;
    private int _purchaseRequest;
    private int _detailRequest;

    [ObservableProperty] private bool _ready = true;
    [ObservableProperty] private bool _readingFile;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _number = "";
    [ObservableProperty] private string _invoiceDate = "";
    [ObservableProperty] private string _vatNumber = "";
    [ObservableProperty] private string _net = "";
    [ObservableProperty] private string _tax = "";
    [ObservableProperty] private string _total = "";
    [ObservableProperty] private string _source = "";
    [ObservableProperty] private string _fileLabel = "Inserimento manuale";
    [ObservableProperty] private bool _forceOcr;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Supplier? _selectedSupplier;
    [ObservableProperty] private IReadOnlyList<Supplier> _suppliers = [];
    [ObservableProperty] private IReadOnlyList<PurchaseChoice> _purchases = [];
    [ObservableProperty] private IReadOnlyList<InvoiceSummary> _archive = [];
    [ObservableProperty] private InvoiceSummary? _selectedInvoice;
    [ObservableProperty] private Invoice? _details;
    [ObservableProperty] private string _linkedOrders = "";
    [ObservableProperty] private InvoiceRow? _selectedRow;
    public ObservableCollection<InvoiceRow> Rows { get; } = [];

    public bool HasDraft => _attachment != null || Rows.Count > 0 || SelectedSupplier != null ||
        new[] { Number, InvoiceDate, VatNumber, Net, Tax, Total }.Any(s => s.Length > 0);

    public Task LoadAsync() => RunAsync(async () =>
    {
        var supplierId = SelectedSupplier?.Id;
        var chosen = Purchases.Where(x => x.Chosen).Select(x => x.Id).ToHashSet();
        Suppliers = await inventory.GetSuppliersAsync();
        SelectedSupplier = Suppliers.FirstOrDefault(x => x.Id == supplierId);
        await LoadPurchasesAsync(SelectedSupplier, chosen);
        await RefreshAsync();
        Status = Suppliers.Count == 0 ? "Registrare un fornitore prima di confermare la fattura." : "";
    });

    partial void OnSelectedSupplierChanged(Supplier? value)
    {
        if (Ready) _ = LoadPurchasesAsync(value, []);
    }

    private async Task LoadPurchasesAsync(Supplier? supplier, HashSet<Guid> selected)
    {
        var request = ++_purchaseRequest;
        Purchases = [];
        if (supplier is null) return;
        try
        {
            var options = await invoices.AvailableAsync(supplier.Id);
            if (request == _purchaseRequest)
                Purchases = options.Select(p => new PurchaseChoice(p) { Chosen = selected.Contains(p.Id) }).ToArray();
        }
        catch (Exception error) { if (request == _purchaseRequest) Report(error); }
    }

    [RelayCommand]
    private Task FindAsync() => RunAsync(RefreshAsync);

    private async Task RefreshAsync()
    {
        SelectedInvoice = null;
        Archive = await invoices.SearchAsync(Search);
    }

    partial void OnSelectedInvoiceChanged(InvoiceSummary? value) => _ = ShowDetailsAsync(value);

    private async Task ShowDetailsAsync(InvoiceSummary? value)
    {
        var request = ++_detailRequest;
        Details = null;
        LinkedOrders = "";
        if (value is null) return;
        try
        {
            var invoice = await invoices.GetAsync(value.Id);
            if (request != _detailRequest) return;
            var orders = await invoices.LinkedAsync(invoice);
            if (request != _detailRequest) return;
            Details = invoice;
            LinkedOrders = orders.Count == 0 ? "Nessun acquisto collegato" :
                "Acquisti collegati: " + string.Join("  •  ", orders.Select(p => new PurchaseChoice(p).Label));
        }
        catch (Exception error) { if (request == _detailRequest) Report(error); }
    }

    public Task ImportAsync(string path) => RunAsync(async () =>
    {
        using var cancellation = new CancellationTokenSource();
        _reading = cancellation;
        ReadingFile = true;
        Status = "Lettura locale in corso…";
        try
        {
            var file = await reader.ReadAsync(path, ForceOcr, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            Clear();
            _attachment = file;
            var fields = file.Fields;
            Source = file.Text;
            FileLabel = file.FileName + (fields.Supplier.Length > 0 ? $" · Fornitore letto: {fields.Supplier}" : "");
            var matches = Suppliers.Where(s => s.Name.Equals(fields.Supplier, StringComparison.OrdinalIgnoreCase)).ToArray();
            SelectedSupplier = matches.Length == 1 ? matches[0] : null;
            Number = fields.Number;
            InvoiceDate = fields.Date;
            VatNumber = fields.VatNumber;
            Net = fields.Net;
            Tax = fields.Tax;
            Total = fields.Total;
            foreach (var row in fields.Rows) Rows.Add(row);
            await LoadPurchasesAsync(SelectedSupplier, []);
            Status = file.Status + " Controllare i campi e le righe prima di confermare.";
        }
        finally { ReadingFile = false; _reading = null; }
    });

    [RelayCommand]
    private void Cancel() => _reading?.Cancel();

    public void Clear()
    {
        _purchaseRequest++;
        _attachment = null;
        Source = Number = InvoiceDate = VatNumber = Net = Tax = Total = Status = "";
        FileLabel = "Inserimento manuale";
        SelectedSupplier = null;
        Purchases = [];
        Rows.Clear();
    }

    [RelayCommand]
    private void AddRow() => Rows.Add(new InvoiceRow());

    [RelayCommand]
    private void RemoveRow()
    {
        if (SelectedRow is not null) Rows.Remove(SelectedRow);
    }

    private Invoice PrepareDraft()
    {
        if (SelectedSupplier is null) throw new InvalidOperationException("Selezionare un fornitore.");
        var fields = new InvoiceFields(SelectedSupplier.Name, Number, InvoiceDate, VatNumber,
            Net, Tax, Total, Rows);
        return InvoiceReview.Prepare(SelectedSupplier.Id, fields,
            Purchases.Where(p => p.Chosen).Select(p => p.Id), _attachment);
    }

    public async Task<InvoicePurchaseViewModel?> PreparePurchaseAsync(bool archived)
    {
        InvoicePurchaseViewModel? review = null;
        await RunAsync(async () =>
        {
            var invoice = archived ? Details ?? throw new InvalidOperationException("Selezionare una fattura.") : PrepareDraft();
            InvoicePurchaseReview.CheckInvoice(invoice);
            var supplier = Suppliers.SingleOrDefault(s => s.Id == invoice.SupplierId)
                ?? throw new InvalidOperationException("Ripristinare il fornitore prima di creare l'acquisto.");
            var ingredients = await inventory.GetIngredientsAsync();
            if (ingredients.Count == 0)
                throw new InvalidOperationException("Registrare almeno un ingrediente nella scheda Ingredienti.");
            review = new InvoicePurchaseViewModel(invoices, logger, invoice, archived, supplier.Name, ingredients);
            Status = "";
        });
        return review;
    }

    public Task PurchaseSavedAsync(InvoicePurchaseViewModel review) => RunAsync(async () =>
    {
        if (review.Saved is not { } purchase) return;
        if (!review.Archived) Clear();
        Search = "";
        await RefreshAsync();
        SelectedInvoice = Archive.FirstOrDefault(x => x.Id == review.Invoice.Id);
        Status = $"Acquisto registrato per la fattura {review.Invoice.Number}. Totale ingredienti {purchase.Total:F2} €. Storico aggiornato.";
    });

    public Task ConfirmAsync(bool confirmed) => RunAsync(async () =>
    {
        var invoice = PrepareDraft();
        await invoices.ConfirmAsync(invoice, confirmed);
        Clear();
        Search = "";
        await RefreshAsync();
        SelectedInvoice = Archive.FirstOrDefault(x => x.Id == invoice.Id);
        Status = "Fattura archiviata. Nessun nuovo acquisto è stato creato.";
    });

    public Task ExportAsync(string destination) => RunAsync(async () =>
    {
        if (Details?.Original is not byte[] original) throw new InvalidOperationException("Nessun allegato disponibile.");
        await reader.ExportAsync(destination, original, CancellationToken.None);
        Status = "Copia dell'originale salvata.";
    });

    private async Task RunAsync(Func<Task> action)
    {
        if (!Ready) return;
        Ready = false;
        try { await action(); }
        catch (OperationCanceledException) { Status = "Lettura annullata. Bozza precedente conservata."; }
        catch (Exception error) { Report(error); }
        finally { Ready = true; }
    }

    private void Report(Exception error)
    {
        logger.LogWarning("Operazione fatture non riuscita ({ErrorType})", error.GetType().Name);
        Status = error is ArgumentException or InvalidOperationException or InvalidDataException
            ? UserMessage(error) : "Operazione non riuscita. Controllare il documento e l'accesso ai file.";
    }
}
