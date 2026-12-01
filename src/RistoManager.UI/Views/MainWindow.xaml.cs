using Microsoft.Win32;
using RistoManager.UI.ViewModels;
using System;
using System.Windows;

namespace RistoManager.UI.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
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
            "Il ripristino sostituirà i dati presenti nel database. Prima verrà creata una copia di sicurezza dello stato corrente. Continuare?",
            "Conferma ripristino",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        var restore = await viewModel.RestoreBackupAsync(dialog.FileName);
        if (restore is not null)
        {
            MessageBox.Show(
                this,
                $"Database ripristinato. La copia dello stato precedente è conservata in:\n{restore.SafetyBackupPath}",
                "Ripristino completato",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }
}
