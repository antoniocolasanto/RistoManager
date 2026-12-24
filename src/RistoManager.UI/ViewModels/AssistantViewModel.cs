using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Management;
using System.Globalization;

namespace RistoManager.UI.ViewModels;

public partial class AssistantViewModel(AssistantService service, ILogger<AssistantViewModel> logger) : ViewModelBase
{
    private CancellationTokenSource? _active;
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSend), nameof(CanDiscover))]
    private bool _enabled;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSend), nameof(CanDiscover), nameof(Busy))]
    private bool _ready = true;
    [ObservableProperty] private string _from = DateTime.Today.ToString("01/MM/yyyy", Italian);
    [ObservableProperty] private string _to = DateTime.Today.ToString("dd/MM/yyyy", Italian);
    [ObservableProperty] private string _question = "";
    [ObservableProperty] private string _status = "Prepara il riepilogo anche con Ollama disattivato.";
    [ObservableProperty] private string _answer = "";
    [ObservableProperty] private IReadOnlyList<string> _models = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSend))] private string? _model;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSend))] private AssistantBrief? _brief;

    public bool CanSend => CanDiscover && Model is not null && Brief is not null;
    public bool CanDiscover => Ready && Enabled;
    public bool Busy => !Ready;

    partial void OnQuestionChanged(string value) => ClearResults();
    partial void OnFromChanged(string value) => ClearResults();
    partial void OnToChanged(string value) => ClearResults();
    partial void OnModelChanged(string? value) => Answer = "";

    private void ClearResults()
    {
        Brief = null;
        Answer = "";
        Status = "Prepara il riepilogo per la domanda e il periodo scelti.";
    }

    partial void OnEnabledChanged(bool value)
    {
        if (!value)
        {
            Cancel();
            Models = [];
            Model = null;
            Answer = "";
        }
        Status = value ? "Avvia Ollama sul PC e premi Cerca modelli." : "Ollama disattivato.";
    }

    [RelayCommand]
    private void Example(string question) => Question = question;

    [RelayCommand]
    private Task PrepareAsync() => RunAsync("Lettura dei report…", async token =>
    {
        Brief = null;
        Answer = "";
        if (!DateOnly.TryParseExact(From.Trim(), "d/M/yyyy", Italian, DateTimeStyles.None, out var from)
            || !DateOnly.TryParseExact(To.Trim(), "d/M/yyyy", Italian, DateTimeStyles.None, out var to))
            throw new ArgumentException("Indica le date nel formato gg/mm/aaaa.");
        var result = await service.PrepareAsync(Question, from, to, token);
        token.ThrowIfCancellationRequested();
        Brief = result;
        Status = "Riepilogo pronto. Controlla i dati prima dell’invio al modello locale.";
    });

    [RelayCommand]
    private Task DiscoverAsync() => !CanDiscover ? Task.CompletedTask : RunAsync("Ricerca dei modelli locali…", async token =>
    {
        Models = [];
        Model = null;
        var models = await service.ModelsAsync(token);
        token.ThrowIfCancellationRequested();
        Models = models;
        Model = models.FirstOrDefault();
        Status = Model is null ? "Nessun modello GGUF locale disponibile in Ollama." : "Seleziona il modello da usare.";
    });

    [RelayCommand]
    private Task SendAsync() => !CanSend ? Task.CompletedTask : RunAsync("Ollama sta elaborando…", async token =>
    {
        Answer = "";
        var text = await service.ExplainAsync(Model!, Brief!, token);
        token.ThrowIfCancellationRequested();
        Answer = text;
        Status = $"Risposta di {Model}. Verifica le conclusioni con i dati del report.";
    });

    [RelayCommand]
    public void Cancel() => _active?.Cancel();

    private async Task RunAsync(string message, Func<CancellationToken, Task> action)
    {
        if (!Ready) return;
        Ready = false;
        Status = message;
        using var source = new CancellationTokenSource();
        _active = source;
        try { await action(source.Token); }
        catch (OperationCanceledException) { Status = "Operazione interrotta."; }
        catch (AssistantUnavailableException ex) { Status = ex.Message; }
        catch (ArgumentException ex) { Status = UserMessage(ex); }
        catch (Exception ex)
        {
            logger.LogWarning("Assistente non disponibile ({ErrorType})", ex.GetType().Name);
            Status = "Operazione non riuscita. Riprova o consulta Dashboard e report.";
        }
        finally
        {
            _active = null;
            Ready = true;
        }
    }
}
