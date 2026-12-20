using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using System.Collections.ObjectModel;

namespace RistoManager.UI.ViewModels;

public partial class SuppliersViewModel(InventoryManagementService management) : ViewModelBase
{
    public ObservableCollection<Supplier> Suppliers { get; } = [];

    [ObservableProperty] private Supplier? _selectedSupplier;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private bool _includeArchived;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _contactName = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _phone = string.Empty;
    [ObservableProperty] private string _address = string.Empty;
    [ObservableProperty] private string _notes = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    partial void OnSelectedSupplierChanged(Supplier? value)
    {
        Name = value?.Name ?? string.Empty;
        ContactName = value?.ContactName ?? string.Empty;
        Email = value?.Email ?? string.Empty;
        Phone = value?.Phone ?? string.Empty;
        Address = value?.Address ?? string.Empty;
        Notes = value?.Notes ?? string.Empty;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            var items = await management.GetSuppliersAsync(SearchText, IncludeArchived);
            Suppliers.Clear();
            foreach (var item in items)
            {
                Suppliers.Add(item);
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Caricamento fornitori non riuscito: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        try
        {
            await management.SaveSupplierAsync(new SupplierInput(
                SelectedSupplier?.Id, Name, ContactName, Email, Phone, Address, Notes));
            StatusMessage = "Fornitore salvato.";
            NewSupplier();
            await LoadAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Salvataggio non riuscito: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private async Task ToggleArchiveAsync()
    {
        if (SelectedSupplier is null)
        {
            return;
        }

        try
        {
            if (SelectedSupplier.IsArchived)
            {
                await management.RestoreSupplierAsync(SelectedSupplier.Id);
                StatusMessage = "Fornitore ripristinato.";
            }
            else
            {
                await management.ArchiveSupplierAsync(SelectedSupplier.Id);
                StatusMessage = "Fornitore archiviato. Gli acquisti precedenti restano consultabili.";
            }

            NewSupplier();
            await LoadAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Operazione non riuscita: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private void NewSupplier()
    {
        if (SelectedSupplier is null) OnSelectedSupplierChanged(null);
        else SelectedSupplier = null;
    }
}
