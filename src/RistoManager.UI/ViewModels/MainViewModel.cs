using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Persistence;
using RistoManager.Infrastructure.Storage;
using System;
using System.Windows;

namespace RistoManager.UI.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _welcomeMessage = "RistoManager - Gestione professionale del ristorante";

    [ObservableProperty]
    private string _statusMessage = "Applicazione avviata correttamente.";

    [ObservableProperty]
    private string _backupStatusMessage = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateLocalBackupCommand))]
    [NotifyPropertyChangedFor(nameof(CanInteract))]
    private bool _isBusy;

    private readonly IDatabaseBackupService _backupService;
    private readonly DatabaseBackupSettings _backupSettings;
    private readonly ILogger<MainViewModel> _logger;

    public IngredientsViewModel Ingredients { get; }
    public SuppliersViewModel Suppliers { get; }
    public PurchasesViewModel Purchases { get; }
    public RecipesViewModel Recipes { get; }
    public MenuViewModel Menu { get; }
    public ReportsViewModel Reports { get; }
    public AssistantViewModel Assistant { get; }
    public ExpensesViewModel Expenses { get; }
    public InvoicesViewModel Invoices { get; }

    public bool CanInteract => !IsBusy;

    public MainViewModel(
        IDatabaseBackupService backupService,
        DatabaseBackupSettings backupSettings,
        AutomaticDatabaseBackupStatus backupStatus,
        ILogger<MainViewModel> logger,
        IngredientsViewModel ingredients,
        SuppliersViewModel suppliers,
        PurchasesViewModel purchases,
        RecipesViewModel recipes,
        MenuViewModel menu,
        ReportsViewModel reports,
        AssistantViewModel assistant,
        ExpensesViewModel expenses,
        InvoicesViewModel invoices)
    {
        _backupService = backupService;
        _backupSettings = backupSettings;
        _logger = logger;
        Ingredients = ingredients;
        Suppliers = suppliers;
        Purchases = purchases;
        Recipes = recipes;
        Menu = menu;
        Reports = reports;
        Assistant = assistant;
        Expenses = expenses;
        Invoices = invoices;
        backupStatus.StatusChanged += OnAutomaticBackupStatusChanged;
        BackupStatusMessage = backupSettings.AutomaticEnabled
            ? $"Backup automatico ogni {backupSettings.AutomaticIntervalHours} ore; conservazione di {backupSettings.RetentionCount} copie."
            : "Backup automatici disattivati; è possibile creare copie manuali.";
        _logger.LogInformation("MainViewModel inizializzato.");
    }

    public async Task InitializeManagementAsync()
    {
        await Task.WhenAll(
            Ingredients.LoadAsync(),
            Reports.LoadAsync(),
            Suppliers.LoadAsync(),
            Recipes.LoadAsync());
    }

    private void OnAutomaticBackupStatusChanged(string message)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            BackupStatusMessage = message;
            return;
        }

        if (!dispatcher.HasShutdownStarted)
        {
            dispatcher.BeginInvoke(new Action(() => BackupStatusMessage = message));
        }
    }

    public async Task CheckScheduledBackupAsync()
    {
        if (!_backupSettings.AutomaticEnabled || IsBusy)
        {
            return;
        }

        IsBusy = true;
        BackupStatusMessage = "Verifica del backup automatico in corso…";

        try
        {
            var backup = await _backupService.CreateScheduledBackupIfDueAsync();
            BackupStatusMessage = backup is null
                ? "È già presente una copia locale recente e verificata."
                : $"Backup automatico creato: {backup.FilePath}";

            if (backup is not null)
            {
                _logger.LogInformation("Backup automatico iniziale creato in {BackupPath}.", backup.FilePath);
            }
        }
        catch (Exception exception)
        {
            BackupStatusMessage = $"Backup automatico non riuscito: {exception.Message}";
            _logger.LogError(exception, "Backup automatico all'avvio non riuscito.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanStartOperation() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanStartOperation))]
    private async Task CreateLocalBackupAsync()
    {
        await CreateManualBackupAsync();
    }

    public async Task<DatabaseBackupResult?> CreateManualBackupAsync(string? destinationFilePath = null)
    {
        if (IsBusy)
        {
            return null;
        }

        IsBusy = true;
        StatusMessage = "Creazione del backup in corso…";

        try
        {
            var backup = await _backupService.CreateManualBackupAsync(destinationFilePath);
            StatusMessage = $"Backup creato: {backup.FilePath}";
            _logger.LogInformation("Backup manuale creato in {BackupPath}.", backup.FilePath);
            return backup;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Backup non riuscito: {exception.Message}";
            _logger.LogError(exception, "Creazione del backup manuale non riuscita.");
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<DatabaseRestoreResult?> RestoreBackupAsync(string backupFilePath)
    {
        if (IsBusy)
        {
            return null;
        }

        IsBusy = true;
        StatusMessage = "Verifica e ripristino del backup in corso…";

        try
        {
            var restore = await _backupService.RestoreBackupAsync(backupFilePath);
            StatusMessage = $"Ripristino completato da: {restore.RestoredFromPath}";
            _logger.LogInformation(
                "Ripristino completato da {BackupPath}; copia di sicurezza: {SafetyBackupPath}.",
                restore.RestoredFromPath,
                restore.SafetyBackupPath);
            return restore;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Ripristino non riuscito: {exception.Message}";
            _logger.LogError(exception, "Ripristino del database non riuscito.");
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
