using Microsoft.Win32;
using RistoManager.UI.ViewModels;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace RistoManager.UI.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += (_, e) =>
        {
            if (DataContext is MainViewModel { Restoring: true, IsBusy: true }) e.Cancel = true;
        };
        Closed += (_, _) => (DataContext as MainViewModel)?.Assistant.Cancel();
        Validation.AddErrorHandler(this, OnInputError);
    }

    private static void OnInputError(object? sender, ValidationErrorEventArgs e)
    {
        if (e.OriginalSource is TextBox { DataContext: ViewModelBase model } &&
            e.Error.BindingInError is BindingExpression binding)
        {
            model.SetInputError(binding.ParentBinding.Path.Path, e.Action == ValidationErrorEventAction.Added);
        }
    }

    private async void ManagementTab_Selected(object sender, RoutedEventArgs e)
    {
        if (sender != e.OriginalSource || sender is not TabItem tab) return;
        if (tab.DataContext is PurchasesViewModel purchases) await purchases.LoadAsync();
        if (tab.DataContext is RecipesViewModel recipes) await recipes.RefreshIngredientsAsync();
        if (tab.DataContext is MenuViewModel menu) await menu.LoadAsync();
        if (tab.DataContext is ExpensesViewModel expenses) await expenses.LoadAsync();
        if (IsLoaded && tab.DataContext is ReportsViewModel reports) await reports.LoadAsync();
        if (tab.DataContext is InvoicesViewModel invoices) await invoices.LoadAsync();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            await viewModel.InitializeManagementAsync();
            await viewModel.CheckScheduledBackupAsync();
        }
    }

    private async void ExternalBackup_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || viewModel.IsBusy)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = ".db",
            Filter = "Backup SQLite (*.db)|*.db",
            FileName = $"ristomanager-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}Z-manual.db",
            OverwritePrompt = false,
            Title = "Salva una copia del database"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var backup = await viewModel.CreateManualBackupAsync(dialog.FileName);
        if (backup is not null)
        {
            MessageBox.Show(
                this,
                $"Copia di backup salvata in:\n{backup.FilePath}",
                "Backup completato",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private async void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || viewModel.IsBusy)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            Filter = "Backup SQLite (*.db)|*.db",
            Multiselect = false,
            Title = "Seleziona il backup da ripristinare"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var confirmation = MessageBox.Show(
            this,
            "Chiudi le altre istanze e salva le modifiche aperte. Il ripristino sostituirà i dati dopo una copia di sicurezza. RistoManager si chiuderà al termine. Continuare?",
            "Conferma ripristino",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        var restore = await viewModel.RestoreBackupAsync(dialog.FileName);
        if (restore is not null)
        {
            MessageBox.Show(
                this,
                $"Database ripristinato. Riapri RistoManager per caricare i dati. Copia dello stato precedente:\n{restore.SafetyBackupPath}",
                "Ripristino completato",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Close();
        }
    }
}
