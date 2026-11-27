namespace RistoManager.Application.Configuration;

/// <summary>
/// Settings that control the lifetime of the desktop application.
/// </summary>
public sealed record AppRuntimeSettings(string ApplicationName, int ShutdownTimeoutSeconds)
{
    public const int MinimumShutdownTimeoutSeconds = 1;
    public const int MaximumShutdownTimeoutSeconds = 120;

    public static AppRuntimeSettings Default { get; } = new("RistoManager", 5);

    public TimeSpan ShutdownTimeout => TimeSpan.FromSeconds(ShutdownTimeoutSeconds);

    public AppRuntimeSettings Validate()
    {
        if (string.IsNullOrWhiteSpace(ApplicationName))
        {
            throw new ArgumentException(
                "Il nome dell'applicazione deve essere valorizzato.",
                nameof(ApplicationName));
        }

        if (ShutdownTimeoutSeconds is < MinimumShutdownTimeoutSeconds or > MaximumShutdownTimeoutSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ShutdownTimeoutSeconds),
                ShutdownTimeoutSeconds,
                $"Il timeout di chiusura deve essere compreso tra {MinimumShutdownTimeoutSeconds} e {MaximumShutdownTimeoutSeconds} secondi.");
        }

        return this;
    }
}
