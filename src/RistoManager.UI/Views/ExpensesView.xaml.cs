using RistoManager.UI.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace RistoManager.UI.Views;

public partial class ExpensesView : UserControl
{
    public ExpensesView() => InitializeComponent();

    private async void Void_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ExpensesViewModel vm && sender is Button { DataContext: Core.Domain.Expense row } &&
            MessageBox.Show(Window.GetWindow(this), $"Annullare la spesa «{row.Description}» di {row.Amount:F2} €? Verrà esclusa dai costi.",
                "Conferma annullamento", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            await vm.VoidAsync(row);
    }
}
