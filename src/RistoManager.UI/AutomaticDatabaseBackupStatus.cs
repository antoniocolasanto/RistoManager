namespace RistoManager.UI;

public sealed class AutomaticDatabaseBackupStatus
{
    public event Action<string>? StatusChanged;

    public void Publish(string message) => StatusChanged?.Invoke(message);
}
