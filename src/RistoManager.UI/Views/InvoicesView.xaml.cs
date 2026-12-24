using Microsoft.Win32;
using RistoManager.UI.ViewModels;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace RistoManager.UI.Views;

public partial class InvoicesView : UserControl
{
    public InvoicesView() => InitializeComponent();

    private InvoicesViewModel Model => (InvoicesViewModel)DataContext;

    private bool MayDiscard() => !Model.HasDraft || MessageBox.Show(Window.GetWindow(this),
        "Eliminare i dati della bozza corrente?", "Sostituisci bozza",
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (MayDiscard()) Model.Clear();
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Fatture (*.pdf, *.png, *.jpg, *.jpeg)|*.pdf;*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true && MayDiscard())
            await Model.ImportAsync(dialog.FileName);
    }

    private bool CommitRows() => Products.CommitEdit(DataGridEditingUnit.Cell, true)
        && Products.CommitEdit(DataGridEditingUnit.Row, true);

    private async void DraftPurchase_Click(object sender, RoutedEventArgs e)
    {
        if (CommitRows()) await ReviewAsync(false);
    }

    private async void ArchivedPurchase_Click(object sender, RoutedEventArgs e) => await ReviewAsync(true);

    private async Task ReviewAsync(bool archived)
    {
        var review = await Model.PreparePurchaseAsync(archived);
        if (review is null || !IsVisible) return;
        var dialog = new InvoicePurchaseWindow(review) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true) await Model.PurchaseSavedAsync(review);
    }

    private async void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitRows()) return;
        var confirmed = MessageBox.Show(Window.GetWindow(this),
            $"Archiviare la fattura {Model.Number} di {Model.SelectedSupplier?.Name} per {Model.Total} €?\n" +
            "Hai verificato i dati e i collegamenti? La conferma non crea acquisti o ingredienti.",
            "Conferma fattura", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (confirmed == MessageBoxResult.Yes) await Model.ConfirmAsync(true);
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (Model.Details?.FileName is not string name)
        {
            Model.Status = "Selezionare una fattura con allegato.";
            return;
        }
        var extension = Path.GetExtension(name);
        var dialog = new SaveFileDialog { FileName = Path.GetFileName(name), Filter = $"Originale|*{extension}",
            DefaultExt = extension, Title = "Salva con un nuovo nome", OverwritePrompt = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await Model.ExportAsync(dialog.FileName);
    }
}
