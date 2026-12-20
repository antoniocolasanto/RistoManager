using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;
using System.Collections.ObjectModel;

namespace RistoManager.UI.ViewModels;

public partial class RecipesViewModel(
    RecipeManagementService management,
    InventoryManagementService inventory) : ViewModelBase
{
    public ObservableCollection<RecipeListEntry> Recipes { get; } = [];
    public ObservableCollection<RecipeVersionEntry> Versions { get; } = [];
    public ObservableCollection<Ingredient> Ingredients { get; } = [];
    public ObservableCollection<RecipeLineForm> Lines { get; } = [];
    public IReadOnlyList<MeasurementUnitOption> UnitOptions => MeasurementUnits.All;

    [ObservableProperty] private RecipeListEntry? _selectedRecipe;
    [ObservableProperty] private Ingredient? _selectedIngredient;
    [ObservableProperty] private RecipeLineForm? _selectedLine;
    [ObservableProperty] private MeasurementUnit _lineUnit = MeasurementUnit.Gram;
    [ObservableProperty] private decimal _lineQuantity = 100m;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private DateTime _effectiveFrom = DateTime.Today;
    [ObservableProperty] private DateTime _costDate = DateTime.Today;
    [ObservableProperty] private int _servings = 1;
    [ObservableProperty] private decimal? _sellingPricePerServing;
    [ObservableProperty] private decimal? _targetFoodCostPercent;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private RecipeCostResult? _costResult;

    public IReadOnlyList<MeasurementUnitOption> AvailableLineUnits => SelectedIngredient is null
        ? UnitOptions
        : UnitOptions.Where(option => MeasurementUnitConverter.GetFamily(option.Unit)
            == MeasurementUnitConverter.GetFamily(SelectedIngredient.BaseUnit)).ToArray();

    partial void OnSelectedIngredientChanged(Ingredient? value)
    {
        OnPropertyChanged(nameof(AvailableLineUnits));
        if (value is not null)
        {
            LineUnit = value.BaseUnit;
        }
    }

    partial void OnSelectedRecipeChanged(RecipeListEntry? value)
    {
        CostResult = null;
        if (value is null)
        {
            return;
        }

        _detailsTask = LoadRecipeDetailsAsync(value.Id);
    }

    private Task _detailsTask = Task.CompletedTask;

    partial void OnCostDateChanged(DateTime value) => ClearCalculation();
    partial void OnTargetFoodCostPercentChanged(decimal? value) => ClearCalculation();

    protected override void OnInputErrorsChanged() => ClearCalculation();

    private void ClearCalculation()
    {
        CostResult = null;
        StatusMessage = HasInputErrors ? InvalidNumber : string.Empty;
    }

    public async Task RefreshIngredientsAsync()
    {
        ClearCalculation();
        try
        {
            var items = await inventory.GetIngredientsAsync();
            var id = SelectedIngredient?.Id;
            var unit = LineUnit;
            Ingredients.Clear();
            foreach (var item in items) Ingredients.Add(item);
            SelectedIngredient = Ingredients.FirstOrDefault(x => x.Id == id) ?? Ingredients.FirstOrDefault();
            if (id == SelectedIngredient?.Id && AvailableLineUnits.Any(x => x.Unit == unit)) LineUnit = unit;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Caricamento ingredienti non riuscito: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            await RefreshRecipesAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Caricamento ricette non riuscito: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private void NewRecipe()
    {
        SelectedRecipe = null;
        Name = string.Empty;
        Description = string.Empty;
        EffectiveFrom = DateTime.Today;
        CostDate = DateTime.Today;
        Servings = 1;
        SellingPricePerServing = null;
        TargetFoodCostPercent = null;
        Versions.Clear();
        Lines.Clear();
        CostResult = null;
        StatusMessage = "Nuova ricetta: aggiungere gli ingredienti e salvare la prima versione.";
    }

    [RelayCommand]
    private void AddLine()
    {
        if (HasInputErrors) { StatusMessage = InvalidNumber; return; }
        if (SelectedIngredient is null || LineQuantity <= 0)
        {
            StatusMessage = "Selezionare un ingrediente e inserire una quantità positiva.";
            return;
        }

        try
        {
            MeasurementUnitConverter.Convert(1m, LineUnit, SelectedIngredient.BaseUnit);
            Lines.Add(new RecipeLineForm(SelectedIngredient.Id, SelectedIngredient.Name, LineQuantity, LineUnit));
            StatusMessage = "Ingrediente aggiunto alla versione in modifica.";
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
            StatusMessage = "Riga rimossa dalla ricetta in preparazione.";
        }
    }

    [RelayCommand]
    private async Task SaveVersionAsync()
    {
        if (HasInputErrors) { StatusMessage = InvalidNumber; return; }
        if (IsBusy)
        {
            return;
        }

        if (Lines.Count == 0)
        {
            StatusMessage = "Aggiungere almeno un ingrediente alla ricetta.";
            return;
        }

        IsBusy = true;
        try
        {
            var recipeId = SelectedRecipe?.Id;
            var savedRecipeId = await management.SaveVersionAsync(new RecipeInput(
                recipeId,
                Name,
                Description,
                DateOnly.FromDateTime(EffectiveFrom),
                Servings,
                SellingPricePerServing,
                Lines.Select(line => new RecipeLineInput(line.IngredientId, line.Quantity, line.Unit)).ToArray()));
            StatusMessage = "Nuova versione della ricetta salvata.";
            await RefreshRecipesAsync();
            CostDate = EffectiveFrom;
            SelectedRecipe = Recipes.FirstOrDefault(recipe => recipe.Id == savedRecipeId);
            await _detailsTask;
            if (SelectedRecipe is not null)
            {
                await CalculateAsync();
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Salvataggio ricetta non riuscito: {UserMessage(exception)}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CalculateAsync()
    {
        if (HasInputErrors) { StatusMessage = InvalidNumber; return; }
        if (SelectedRecipe is null)
        {
            StatusMessage = "Selezionare una ricetta salvata.";
            return;
        }

        try
        {
            var id = SelectedRecipe.Id;
            var date = CostDate;
            var target = TargetFoodCostPercent;
            var result = await management.CalculateCostAsync(id, DateOnly.FromDateTime(date), target);
            if (SelectedRecipe?.Id != id || date != CostDate || target != TargetFoodCostPercent || HasInputErrors) return;
            CostResult = result;
            StatusMessage = CostResult.MissingPriceIngredients.Count == 0
                ? $"Calcolo completato per la versione {result.RecipeVersionNumber} al {result.CostDate:dd/MM/yyyy}."
                : $"Costo non determinabile: mancano prezzi storici per {string.Join(", ", CostResult.MissingPriceIngredients)}.";
        }
        catch (Exception exception)
        {
            CostResult = null;
            StatusMessage = $"Calcolo non riuscito: {UserMessage(exception)}";
        }
    }

    [RelayCommand]
    private async Task ToggleArchiveAsync()
    {
        if (SelectedRecipe is null)
        {
            return;
        }

        try
        {
            var recipeId = SelectedRecipe.Id;
            if (SelectedRecipe.IsArchived)
            {
                await management.RestoreAsync(recipeId);
                StatusMessage = "Ricetta ripristinata.";
            }
            else
            {
                await management.ArchiveAsync(recipeId);
                StatusMessage = "Ricetta archiviata.";
            }

            await RefreshRecipesAsync();
            SelectedRecipe = Recipes.FirstOrDefault(recipe => recipe.Id == recipeId);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Operazione non riuscita: {UserMessage(exception)}";
        }
    }

    private async Task RefreshRecipesAsync()
    {
        var recipes = await management.GetRecipesAsync(includeArchived: true);
        Recipes.Clear();
        foreach (var recipe in recipes)
        {
            Recipes.Add(recipe);
        }
    }

    private async Task LoadRecipeDetailsAsync(Guid recipeId)
    {
        try
        {
            var details = await management.GetRecipeDetailsAsync(recipeId);
            if (details is null || SelectedRecipe?.Id != recipeId)
            {
                return;
            }

            Name = details.Name;
            Description = details.Description ?? string.Empty;
            Versions.Clear();
            foreach (var version in details.Versions)
            {
                Versions.Add(version);
            }

            if (details.Versions.FirstOrDefault() is { } current)
            {
                EffectiveFrom = current.EffectiveFrom.ToDateTime(TimeOnly.MinValue);
                Servings = current.Servings;
                SellingPricePerServing = current.SellingPricePerServing;
                Lines.Clear();
                foreach (var line in details.CurrentLines)
                {
                    Lines.Add(new RecipeLineForm(line.IngredientId, line.IngredientName, line.Quantity, line.Unit));
                }
            }

            CostResult = null;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Lettura della ricetta non riuscita: {UserMessage(exception)}";
        }
    }
}
