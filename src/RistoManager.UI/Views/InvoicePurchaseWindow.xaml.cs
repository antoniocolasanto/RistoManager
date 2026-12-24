using System.ComponentModel;
using System.Windows;
using RistoManager.UI.ViewModels;

namespace RistoManager.UI.Views;

public partial class InvoicePurchaseWindow : Window
{
    private readonly InvoicePurchaseViewModel _review;

    public InvoicePurchaseWindow(InvoicePurchaseViewModel review)
    {
        InitializeComponent();
        DataContext = _review = review;
    }

    private void Window_Closing(object? sender, CancelEventArgs e) => e.Cancel = !_review.Ready;

    private async void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (await _review.ConfirmAsync()) DialogResult = true;
    }
}
