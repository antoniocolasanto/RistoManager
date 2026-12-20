using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;
using System.Collections.ObjectModel;

namespace RistoManager.UI.ViewModels;

public partial class IngredientsViewModel(InventoryManagementService management) : ViewModelBase
{
    public ObservableCollection<Ingredient> Ingredients { get; } = [];
    public IReadOnlyList<MeasurementUnitOption> UnitOptions => MeasurementUnits.All;

    [ObservableProperty] private Ingredient? _selectedIngredient;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private bool _includeArchived;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _category = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private MeasurementUnit _baseUnit = MeasurementUnit.Gram;
    [ObservableProperty] private decimal? _nutritionBasisQuantity;
    [ObservableProperty] private MeasurementUnit _nutritionBasisUnit = MeasurementUnit.Gram;
    [ObservableProperty] private decimal? _caloriesPerBasis;
    [ObservableProperty] private decimal? _proteinGramsPerBasis;
    [ObservableProperty] private decimal? _carbohydrateGramsPerBasis;
    [ObservableProperty] private decimal? _fatGramsPerBasis;
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedIngredientChanged(Ingredient? value)
    {
        Name = value?.Name ?? string.Empty;
        Category = value?.Category ?? string.Empty;
        Description = value?.Description ?? string.Empty;
        BaseUnit = value?.BaseUnit ?? MeasurementUnit.Gram;
        NutritionBasisQuantity = value?.Nutrition?.BasisQuantity;
        NutritionBasisUnit = value?.Nutrition?.BasisUnit ?? BaseUnit;
        CaloriesPerBasis = value?.Nutrition?.Calories;
        ProteinGramsPerBasis = value?.Nutrition?.ProteinGrams;
        CarbohydrateGramsPerBasis = value?.Nutrition?.CarbohydrateGrams;
        FatGramsPerBasis = value?.Nutrition?.FatGrams;
    }

    partial void OnBaseUnitChanged(MeasurementUnit value)
    {
        if (MeasurementUnitConverter.GetFamily(NutritionBasisUnit) != MeasurementUnitConverter.GetFamily(value))
        {
            NutritionBasisUnit = value;
        }
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            var items = await management.GetIngredientsAsync(SearchText, IncludeArchived);
            Ingredients.Clear();
            foreach (var item in items)
            {
                Ingredients.Add(item);
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Caricamento ingredienti non riuscito: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (HasInputErrors) { StatusMessage = InvalidNumber; return; }
        IsBusy = true;
        try
        {
            var hasNutrition = CaloriesPerBasis is not null
                || ProteinGramsPerBasis is not null
                || CarbohydrateGramsPerBasis is not null
                || FatGramsPerBasis is not null;
            await management.SaveIngredientAsync(new IngredientInput(
                SelectedIngredient?.Id,
                Name,
                Category,
                Description,
                BaseUnit,
                hasNutrition ? NutritionBasisQuantity ?? 100m : null,
                hasNutrition ? NutritionBasisUnit : null,
                CaloriesPerBasis,
                ProteinGramsPerBasis,
                CarbohydrateGramsPerBasis,
                FatGramsPerBasis));
            StatusMessage = "Ingrediente salvato.";
            NewIngredient();
            await LoadAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Salvataggio non riuscito: {UserMessage(exception)}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ToggleArchiveAsync()
    {
        if (SelectedIngredient is null)
        {
            return;
        }

        try
        {
            if (SelectedIngredient.IsArchived)
            {
                await management.RestoreIngredientAsync(SelectedIngredient.Id);
                StatusMessage = "Ingrediente ripristinato.";
            }
            else
            {
                await management.ArchiveIngredientAsync(SelectedIngredient.Id);
                StatusMessage = "Ingrediente archiviato. Lo storico resta disponibile.";
            }

            NewIngredient();
            await LoadAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Operazione non riuscita: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private void NewIngredient()
    {
        if (SelectedIngredient is null) OnSelectedIngredientChanged(null);
        else SelectedIngredient = null;
    }
}
