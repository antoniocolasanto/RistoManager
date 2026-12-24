using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.IO;

namespace RistoManager.UI.ViewModels;

public abstract partial class PeriodViewModel(ILogger logger) : ViewModelBase
{
    protected static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");
    [ObservableProperty] private string _from = DateTime.Today.ToString("01/MM/yyyy", Italian);
    [ObservableProperty] private string _to = DateTime.Today.ToString("dd/MM/yyyy", Italian);
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _ready = true;

    protected static DateOnly ParseDate(string text) =>
        DateOnly.TryParseExact(text.Trim(), "d/M/yyyy", Italian, DateTimeStyles.None, out var date)
            ? date : throw new ArgumentException("Inserire la data nel formato gg/mm/aaaa.");

    protected async Task RunAsync(Func<Task> action)
    {
        if (!Ready) return;
        Ready = false;
        Status = "Operazione in corso…";
        try { await action(); }
        catch (Exception ex)
        {
            LogError(ex);
            Status = ex switch
            {
                ArgumentException or InvalidOperationException => UserMessage(ex),
                IOException or UnauthorizedAccessException => "Impossibile scrivere il file. Scegliere una cartella accessibile e un nome nuovo.",
                _ => "Operazione non riuscita. Aggiornare i dati e consultare il log se il problema persiste."
            };
        }
        finally { Ready = true; }
    }

    [RelayCommand]
    private Task YearAsync()
    {
        From = DateTime.Today.ToString("01/01/yyyy", Italian);
        To = DateTime.Today.ToString("dd/MM/yyyy", Italian);
        return LoadAsync();
    }

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async () =>
    {
        var from = ParseDate(From);
        var to = ParseDate(To);
        await RefreshAsync(from, to);
    });

    protected void LogError(Exception error) =>
        logger.LogError("Operazione su spese o report non riuscita ({ErrorType})", error.GetType().Name);
    protected abstract Task RefreshAsync(DateOnly from, DateOnly to);
}
