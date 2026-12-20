using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using RistoManager.Core.Financial;
using RistoManager.Core.Units;
using System.Collections.ObjectModel;

namespace RistoManager.UI.ViewModels;

public partial class PurchasesViewModel(InventoryManagementService management) : ViewModelBase
{
    public ObservableCollection<Supplier> Suppliers { get; } = [];
    public ObservableCollection<Ingredient> Ingredients { get; } = [];
    public ObservableCollection<PurchaseLineForm> Lines { get; } = [];
    public ObservableCollection<PurchaseHistoryEntry> History { get; } = [];
    public ObservableCollection<PurchaseHistoryEntry> SelectedPriceHistory { get; } = [];
    public IReadOnlyList<MeasurementUnitOption> UnitOptions => MeasurementUnits.All;

    [ObservableProperty] private Supplier? _selectedSupplier;
    [ObservableProperty] private Ingredient? _selectedIngredient;
    [ObservableProperty] private Ingredient? _priceHistoryIngredient;
    [ObservableProperty] private PurchaseLineForm? _selectedLine;
    [ObservableProperty] private MeasurementUnit _packageContentUnit = MeasurementUnit.Gram;
    [ObservableProperty] private decimal _packageCount = 1m;
    [ObservableProperty] private decimal _packageContentQuantity = 1m;
    [ObservableProperty] private decimal _pricePerPackage;
    [ObservableProperty] private DateTime _purchaseDate = DateTime.Today;
    [ObservableProperty] private string _documentReference = string.Empty;
    [ObservableProperty] private string _notes = string.Empty;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public IReadOnlyList<MeasurementUnitOption> AvailablePackageUnits => SelectedIngredient is null
        ? UnitOptions
        : UnitOptions.Where(option => MeasurementUnitConverter.GetFamily(option.Unit)
            == MeasurementUnitConverter.GetFamily(SelectedIngredient.BaseUnit)).ToArray();

    partial void OnSelectedIngredientChanged(Ingredient? value)
    {
        OnPropertyChanged(nameof(AvailablePackageUnits));
        if (value is not null)
        {
            PackageContentUnit = value.BaseUnit;
        }
    }

    partial void OnPriceHistoryIngredientChanged(Ingredient? value) => _ = LoadPriceHistoryAsync();

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            var suppliers = await management.GetSuppliersAsync();
            var ingredients = await management.GetIngredientsAsync();
            var supplierId = SelectedSupplier?.Id;
            var ingredientId = SelectedIngredient?.Id;
            var historyId = PriceHistoryIngredient?.Id;
            var unit = PackageContentUnit;
            Suppliers.Clear();
            Ingredients.Clear();
            foreach (var supplier in suppliers)
            {
                Suppliers.Add(supplier);
            }

            foreach (var ingredient in ingredients)
            {
                Ingredients.Add(ingredient);
            }

            SelectedSupplier = Suppliers.FirstOrDefault(x => x.Id == supplierId) ?? Suppliers.FirstOrDefault();
            SelectedIngredient = Ingredients.FirstOrDefault(x => x.Id == ingredientId) ?? Ingredients.FirstOrDefault();
            if (ingredientId == SelectedIngredient?.Id && AvailablePackageUnits.Any(x => x.Unit == unit))
                PackageContentUnit = unit;
            PriceHistoryIngredient = Ingredients.FirstOrDefault(x => x.Id == historyId) ?? Ingredients.FirstOrDefault();
            await RefreshHistoryAsync();
            StatusMessage = $"{Suppliers.Count} fornitori e {Ingredients.Count} ingredienti disponibili.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Caricamento acquisti non riuscito: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private void AddLine()
    {
        if (HasInputErrors) { StatusMessage = InvalidNumber; return; }
        if (SelectedIngredient is null || PackageCount <= 0 || PackageContentQuantity <= 0 || PricePerPackage < 0)
        {
            StatusMessage = "Selezionare un ingrediente e inserire confezioni, contenuto e prezzo validi.";
            return;
        }

        try
        {
            MeasurementUnitConverter.Convert(1m, PackageContentUnit, SelectedIngredient.BaseUnit);
            var roundedPackagePrice = FinancialPrecision.RoundPackagePrice(PricePerPackage);
            var lineTotal = FinancialPrecision.RoundCurrency(PackageCount * roundedPackagePrice);
            Lines.Add(new PurchaseLineForm(
                SelectedIngredient.Id,
                SelectedIngredient.Name,
                PackageCount,
                PackageContentQuantity,
                PackageContentUnit,
                roundedPackagePrice,
                lineTotal));
            StatusMessage = $"Riga aggiunta. Totale riga: {lineTotal:C2}.";
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }

    [RelayCommand]
    private void RemoveLine()
    {
        if (SelectedLine is not null)
        {
            Lines.Remove(SelectedLine);
            SelectedLine = null;
            StatusMessage = "Riga rimossa dall'acquisto in preparazione.";
        }
    }

    [RelayCommand]
    private async Task SavePurchaseAsync()
    {
        if (HasInputErrors) { StatusMessage = InvalidNumber; return; }
        if (IsBusy)
        {
            return;
        }

        if (SelectedSupplier is null || Lines.Count == 0)
        {
            StatusMessage = "Selezionare un fornitore e aggiungere almeno una riga.";
            return;
        }

        IsBusy = true;
        try
        {
            await management.CreatePurchaseAsync(new PurchaseInput(
                SelectedSupplier.Id,
                DateOnly.FromDateTime(PurchaseDate),
                DocumentReference,
                Notes,
                Lines.Select(line => new PurchaseLineInput(
                    line.IngredientId,
                    line.PackageCount,
                    line.PackageContentQuantity,
                    line.PackageContentUnit,
                    line.PricePerPackage)).ToArray()));
            Lines.Clear();
            DocumentReference = string.Empty;
            Notes = string.Empty;
            StatusMessage = "Acquisto registrato nello storico.";
            await RefreshHistoryAsync();
            await LoadPriceHistoryAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Registrazione acquisto non riuscita: {UserMessage(exception)}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshHistoryAsync()
    {
        try
        {
            var entries = await management.GetPurchaseHistoryAsync(
                SearchText,
                FromDate is null ? null : DateOnly.FromDateTime(FromDate.Value),
                ToDate is null ? null : DateOnly.FromDateTime(ToDate.Value));
            History.Clear();
            foreach (var entry in entries)
            {
                History.Add(entry);
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Lettura dello storico non riuscita: {UserMessage(exception)}";
        }
    }

    private int _historyRequest;
    private async Task LoadPriceHistoryAsync()
    {
        var request = ++_historyRequest;
        SelectedPriceHistory.Clear();
        if (PriceHistoryIngredient is null)
        {
            return;
        }

        try
        {
            var entries = await management.GetIngredientPriceHistoryAsync(PriceHistoryIngredient.Id);
            if (request != _historyRequest) return;
            foreach (var entry in entries)
            {
                SelectedPriceHistory.Add(entry);
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Lettura prezzi non riuscita: {UserMessage(exception)}";
        }
    }
}
