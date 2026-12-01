namespace RistoManager.Infrastructure.Storage;

public sealed record DatabaseBackupSettings(
    bool AutomaticEnabled,
    int AutomaticIntervalHours,
    int RetentionCount)
{
    public const bool DefaultAutomaticEnabled = true;
    public const int DefaultAutomaticIntervalHours = 24;
    public const int DefaultRetentionCount = 30;

    public static DatabaseBackupSettings Default { get; } = new(
        DefaultAutomaticEnabled,
        DefaultAutomaticIntervalHours,
        DefaultRetentionCount);

    public DatabaseBackupSettings Validate()
    {
        if (AutomaticIntervalHours is < 1 or > 168)
        {
            throw new ArgumentOutOfRangeException(
                nameof(AutomaticIntervalHours),
                AutomaticIntervalHours,
                "L'intervallo automatico dei backup deve essere compreso tra 1 e 168 ore.");
        }

        if (RetentionCount is < 2 or > 365)
        {
            throw new ArgumentOutOfRangeException(
                nameof(RetentionCount),
                RetentionCount,
                "Il numero di copie conservate deve essere compreso tra 2 e 365.");
        }

        return this;
    }
}
