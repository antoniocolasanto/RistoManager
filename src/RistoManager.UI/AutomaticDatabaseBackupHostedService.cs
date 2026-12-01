using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Persistence;
using RistoManager.Infrastructure.Storage;

namespace RistoManager.UI;

internal sealed class AutomaticDatabaseBackupHostedService(
    IDatabaseBackupService backupService,
    DatabaseBackupSettings settings,
    AutomaticDatabaseBackupStatus backupStatus,
    ILogger<AutomaticDatabaseBackupHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.AutomaticEnabled)
        {
            logger.LogInformation("Backup automatici disattivati dalla configurazione.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(CheckInterval, stoppingToken).ConfigureAwait(false);
                var backup = await backupService
                    .CreateScheduledBackupIfDueAsync(stoppingToken)
                    .ConfigureAwait(false);

                if (backup is not null)
                {
                    logger.LogInformation("Backup automatico periodico creato in {BackupPath}.", backup.FilePath);
                    backupStatus.Publish($"Backup automatico creato: {backup.FilePath}");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Backup automatico periodico non riuscito; verrà ritentato più tardi.");
                backupStatus.Publish($"Backup automatico non riuscito: {exception.Message}");
            }
        }
    }
}
