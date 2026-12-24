using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;
using System.Globalization;

namespace RistoManager.UI.ViewModels;

public sealed record MenuLineOption(RecipeLine Line)
{
    public string Label => $"{Line.LineNumber}. {Line.IngredientNameAtVersion} · {Line.Quantity:G29} {MeasurementUnitConverter.GetSymbol(Line.Unit)}";
}

public sealed record MenuResultRow(string Label, RecipeCostResult Result);

public partial class MenuViewModel(MenuService service, RecipeManagementService recipes,
    InventoryManagementService inventory, ILogger<MenuViewModel> logger) : ViewModelBase
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");
    private IReadOnlyList<Ingredient> _ingredients = [];
    private bool _refreshing;

    [ObservableProperty] private bool _ready = true;
    [ObservableProperty] private bool _includeArchived;
    [ObservableProperty] private string _status = string.Empty;
    [ObservableProperty] private IReadOnlyList<MenuDish> _dishes = [];
    [ObservableProperty] private IReadOnlyList<RecipeListEntry> _recipesList = [];
    [ObservableProperty] private MenuDish? _selectedDish;
    [ObservableProperty] private RecipeListEntry? _selectedRecipe;
    [ObservableProperty] private string _dishName = string.Empty;
    [ObservableProperty] private string _price = string.Empty;
    [ObservableProperty] private DateTime? _analysisDate = DateTime.Today;
    [ObservableProperty] private DateTime? _referenceDate = DateTime.Today.AddMonths(-1);
    [ObservableProperty] private string _trialPrice = string.Empty;
    [ObservableProperty] private IReadOnlyList<MenuLineOption> _lines = [];
    [ObservableProperty] private MenuLineOption? _selectedLine;
    [ObservableProperty] private IReadOnlyList<Ingredient> _alternatives = [];
    [ObservableProperty] private Ingredient? _replacement;
    [ObservableProperty] private IReadOnlyList<MenuResultRow> _rows = [];
    [ObservableProperty] private string _summary = string.Empty;
    [ObservableProperty] private string _archiveLabel = "Archivia";

    [RelayCommand]
    public Task LoadAsync() => RunAsync(() => ReloadAsync(SelectedDish?.Id));

    private async Task ReloadAsync(Guid? id)
    {
        _refreshing = true;
        try
        {
            var list = await service.ListAsync(IncludeArchived);
            RecipesList = await recipes.GetRecipesAsync();
            _ingredients = await inventory.GetIngredientsAsync();
            Dishes = list;
            SelectedDish = list.FirstOrDefault(dish => dish.Id == id) ?? list.FirstOrDefault();
            PopulateEditor();
        }
        finally { _refreshing = false; }

        if (SelectedDish is not null)
        {
            try { await AnalyzeAsync(null); }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException)
            {
                Status = UserMessage(error);
            }
        }
        else Status = RecipesList.Count == 0 ? "Crea prima una ricetta nella scheda Ricette e food cost."
            : "Scegli una ricetta e inserisci il prezzo per porzione.";
    }

    partial void OnIncludeArchivedChanged(bool value) => _ = LoadAsync();

    partial void OnSelectedDishChanged(MenuDish? value)
    {
        if (_refreshing) return;
        PopulateEditor();
        if (value is not null) _ = CompareAsync();
    }

    private void PopulateEditor()
    {
        SelectedRecipe = RecipesList.FirstOrDefault(recipe => recipe.Id == SelectedDish?.RecipeId);
        DishName = SelectedDish?.Name ?? string.Empty;
        Price = SelectedDish?.Price.ToString("F2", Italian) ?? string.Empty;
        ArchiveLabel = SelectedDish?.IsArchived == true ? "Ripristina" : "Archivia";
        TrialPrice = string.Empty;
        ClearAnalysis();
    }

    [RelayCommand]
    private void NewDish()
    {
        SelectedDish = null;
        PopulateEditor();
        Status = "Nuovo piatto. Scegli la ricetta e il prezzo per porzione.";
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (SelectedRecipe is null) throw new InvalidOperationException("Selezionare una ricetta attiva.");
        var saved = await service.SaveAsync(SelectedDish, DishName, SelectedRecipe.Id, ParsePrice(Price));
        await ReloadAsync(saved.Id);
        Status = "Piatto salvato. " + Status;
    });

    [RelayCommand]
    private Task ToggleArchiveAsync() => RunAsync(async () =>
    {
        var dish = RequireDish();
        await service.SetArchivedAsync(dish, !dish.IsArchived);
        await ReloadAsync(dish.Id);
        Status = (dish.IsArchived ? "Piatto ripristinato. " : "Piatto archiviato. ") + Status;
    });

    private MenuDish RequireDish() => SelectedDish ?? throw new InvalidOperationException("Prima seleziona un piatto salvato.");

    private static decimal ParsePrice(string text) =>
        decimal.TryParse(text, NumberStyles.Integer | NumberStyles.AllowDecimalPoint, Italian, out var value)
            ? value : throw new InvalidOperationException("Inserire un prezzo valido usando la virgola per i decimali.");

    partial void OnAnalysisDateChanged(DateTime? value) => ClearAnalysis();
    partial void OnReferenceDateChanged(DateTime? value) => ClearAnalysis();

    private void ClearAnalysis()
    {
        Lines = [];
        SelectedLine = null;
        Rows = [];
        Summary = string.Empty;
        Status = "Premi Confronta per aggiornare i dati.";
    }

    partial void OnSelectedLineChanged(MenuLineOption? value)
    {
        Replacement = null;
        Alternatives = value is null ? [] : _ingredients.Where(item => item.Id != value.Line.IngredientId &&
            MeasurementUnitConverter.GetFamily(item.BaseUnit) == MeasurementUnitConverter.GetFamily(value.Line.Unit)).ToArray();
        ClearSimulation();
    }

    partial void OnTrialPriceChanged(string value) => ClearSimulation();
    partial void OnReplacementChanged(Ingredient? value) => ClearSimulation();

    private void ClearSimulation()
    {
        if (Rows.Count < 3) return;
        Rows = Rows.Take(2).ToArray();
        Summary = string.Empty;
        Status = "Simulazione rimossa. Premi Simula per ricalcolare.";
    }

    [RelayCommand]
    private Task CompareAsync() => RunAsync(() => AnalyzeAsync(null));

    [RelayCommand]
    private Task ResetScenarioAsync()
    {
        TrialPrice = string.Empty;
        SelectedLine = null;
        return CompareAsync();
    }

    [RelayCommand]
    private Task SimulateAsync() => RunAsync(async () =>
    {
        decimal? price = string.IsNullOrWhiteSpace(TrialPrice) ? null : ParsePrice(TrialPrice);
        if (price is null && SelectedLine is null)
            throw new InvalidOperationException("Inserisci un prezzo di prova o scegli una sostituzione.");
        await AnalyzeAsync(new MenuScenario(price, SelectedLine?.Line.Id, Replacement?.Id));
    });

    private async Task AnalyzeAsync(MenuScenario? scenario)
    {
        Rows = [];
        Summary = string.Empty;
        var dish = RequireDish();
        if (AnalysisDate is not DateTime date || ReferenceDate is not DateTime reference)
            throw new InvalidOperationException("Selezionare entrambe le date.");
        var result = await service.AnalyzeAsync(dish, DateOnly.FromDateTime(date),
            DateOnly.FromDateTime(reference), scenario);
        if (scenario is null)
        {
            SelectedLine = null;
            Lines = result.Lines.Select(line => new MenuLineOption(line)).ToArray();
        }
        var rows = new List<MenuResultRow>
        {
            new($"Prezzi al {reference:dd/MM/yy}", result.PreviousPrices),
            new($"Analisi al {date:dd/MM/yy}", result.Current)
        };
        if (result.Simulation is not null) rows.Add(new("Simulazione", result.Simulation));
        Rows = rows;
        Summary = $"Ricetta v{result.Current.RecipeVersionNumber} · Porzioni: {result.Servings}   |   Variazione costo: {Delta(result.CostChange)}";
        if (scenario is not null) Summary += $"   |   Variazione margine simulato: {Delta(result.MarginChange)}";
        var warnings = rows.Where(row => row.Result.MissingPriceIngredients.Count > 0)
            .Select(row => $"{row.Label} — prezzi mancanti per {string.Join(", ", row.Result.MissingPriceIngredients)}.");
        Status = (RecipesList.Any(recipe => recipe.Id == dish.RecipeId) ? "" : "Ricetta archiviata. ")
            + string.Join(" ", warnings);
    }

    private static string Delta(decimal? value) => value?.ToString("+0.00## €;-0.00## €;0.00 €", Italian) ?? "n.d.";

    private async Task RunAsync(Func<Task> action)
    {
        if (!Ready) return;
        Ready = false;
        Status = "Aggiornamento in corso…";
        try { await action(); }
        catch (Exception error)
        {
            logger.LogWarning("Operazione menu non riuscita ({ErrorType})", error.GetType().Name);
            Status = error is ArgumentException or InvalidOperationException ? UserMessage(error)
                : "Operazione non riuscita. Ricaricare il menu e controllare il registro.";
        }
        finally { Ready = true; }
    }
}
