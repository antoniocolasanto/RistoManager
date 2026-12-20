using CommunityToolkit.Mvvm.ComponentModel;

namespace RistoManager.UI.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    private readonly HashSet<string> _invalidFields = [];
    protected const string InvalidNumber = "Correggere i campi evidenziati. Usare la virgola per i decimali.";
    protected bool HasInputErrors => _invalidFields.Count > 0;

    public void SetInputError(string field, bool invalid)
    {
        if (invalid) _invalidFields.Add(field);
        else _invalidFields.Remove(field);
        OnInputErrorsChanged();
    }

    protected virtual void OnInputErrorsChanged() { }

    protected static string UserMessage(Exception error) =>
        error is ArgumentException ? error.Message.Split(" (Parameter '")[0] : error.Message;
}
