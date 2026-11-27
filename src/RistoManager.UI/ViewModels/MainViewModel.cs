using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace RistoManager.UI.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _welcomeMessage = "RistoManager - Gestione professionale del ristorante";

    [ObservableProperty]
    private string _statusMessage = "Applicazione avviata correttamente.";

    public MainViewModel(ILogger<MainViewModel> logger)
    {
        logger.LogInformation("MainViewModel inizializzato.");
    }
}
