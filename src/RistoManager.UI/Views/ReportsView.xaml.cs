using RistoManager.UI.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace RistoManager.UI.Views;

public partial class ReportsView : UserControl
{
    public ReportsView() => InitializeComponent();

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ReportsViewModel vm) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Report CSV (*.csv)|*.csv", DefaultExt = ".csv", OverwritePrompt = false,
            FileName = $"RistoManager-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
            Title = "Esporta report in un nuovo file CSV"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await vm.ExportAsync(dialog.FileName);
    }
}
