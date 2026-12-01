namespace RistoManager.Application.Persistence;

public interface IDatabaseBackupService
{
    Task<DatabaseBackupResult> CreateManualBackupAsync(
        string? destinationFilePath = null,
        CancellationToken cancellationToken = default);

    Task<DatabaseBackupResult?> CreateScheduledBackupIfDueAsync(
        CancellationToken cancellationToken = default);

    Task<DatabaseBackupResult> CreateBeforeMigrationBackupAsync(
        CancellationToken cancellationToken = default);

    Task<DatabaseRestoreResult> RestoreBackupAsync(
        string backupFilePath,
        CancellationToken cancellationToken = default);
}
