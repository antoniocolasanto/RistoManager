using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;

namespace RistoManager.UI.ViewModels;

public partial class ExpensesViewModel(ExpenseService service, ILogger<ExpensesViewModel> logger) : PeriodViewModel(logger)
{
    private IReadOnlyList<Expense> _rows = [];
    [ObservableProperty] private IReadOnlyList<InvoiceBalance> _invoices = [];
    [ObservableProperty] private string _date = DateTime.Today.ToString("dd/MM/yyyy", Italian);
    [ObservableProperty] private string _category = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _amount = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Balance))] private InvoiceBalance? _invoice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Balance), nameof(FormTitle))] private Expense? _editing;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Rows), nameof(Subtotal))] private string _filter = "";

    public string FormTitle => Editing is null ? "Nuova spesa" : "Modifica spesa";
    public string Balance => Invoice is not { } bill ? "Senza fattura. Verificare che il costo non sia già registrato." :
        $"Disponibile: {(bill.Remaining + (Editing?.InvoiceId == bill.Id ? Editing.Amount : 0m)).ToString("N2", Italian)} €" +
        (bill.GrossOnly ? " · Solo totale lordo disponibile. Verificare l’IVA." : " sull’imponibile.");
    public IEnumerable<Expense> Rows => _rows.Where(e => e.Category.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase));
    public string Subtotal => $"Totale visibile, escluse le spese annullate    {Rows.Where(e => !e.IsVoided).Sum(e => e.Amount).ToString("N2", Italian)} €";

    protected override async Task RefreshAsync(DateOnly from, DateOnly to)
    {
        var rows = await service.ListAsync(from, to);
        var invoices = await service.BalancesAsync();
        var id = Invoice?.Id;
        Invoices = invoices;
        Invoice = invoices.FirstOrDefault(b => b.Id == id);
        _rows = rows;
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(Subtotal));
        Status = $"Registro dal {from:dd/MM/yyyy} al {to:dd/MM/yyyy}.";
    }

    [RelayCommand]
    private void Edit(Expense row)
    {
        if (row.IsVoided) return;
        Editing = row;
        Date = row.Date.ToString("dd/MM/yyyy", Italian);
        Category = row.Category;
        Description = row.Description;
        Amount = row.Amount.ToString("F2", Italian);
        Invoice = Invoices.FirstOrDefault(i => i.Id == row.InvoiceId);
    }

    [RelayCommand]
    private void ClearInvoice() => Invoice = null;

    [RelayCommand]
    private void Reset()
    {
        Editing = null;
        Date = DateTime.Today.ToString("dd/MM/yyyy", Italian);
        Category = Description = Amount = "";
        Invoice = null;
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        var date = ParseDate(Date);
        var amount = InvoiceReview.Number(Amount, "importo") ?? throw new ArgumentException("Indicare l’importo.");
        await service.SaveAsync(new(date, Category, Description, amount, Invoice?.Id), Editing);
        Reset();
        Filter = "";
        if (!DateOnly.TryParse(From, Italian, out var from) || !DateOnly.TryParse(To, Italian, out var to)
            || date < from || date > to)
        {
            from = new DateOnly(date.Year, date.Month, 1);
            to = new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
            From = from.ToString("dd/MM/yyyy", Italian);
            To = to.ToString("dd/MM/yyyy", Italian);
        }
        await RefreshAfterWriteAsync(from, to, "Spesa salvata.");
    });

    public Task VoidAsync(Expense row) => RunAsync(async () =>
    {
        var from = ParseDate(From);
        var to = ParseDate(To);
        if (from > to) throw new ArgumentException("Verificare il periodo.");
        await service.VoidAsync(row);
        if (Editing?.Id == row.Id) Reset();
        await RefreshAfterWriteAsync(from, to, "Spesa annullata.");
    });

    private async Task RefreshAfterWriteAsync(DateOnly from, DateOnly to, string result)
    {
        try
        {
            await RefreshAsync(from, to);
            Status = result + " " + Status;
        }
        catch (Exception ex)
        {
            LogError(ex);
            Status = result + " Elenco non aggiornato. Premere Aggiorna.";
        }
    }
}
