using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Persistence;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace RistoManager.Infrastructure.Storage;

public sealed class DatabaseInitializer(
    IDbContextFactory<RistoManagerDbContext> contextFactory,
    IDatabaseBackupService backupService,
    SqliteDatabaseOptions options,
    DatabaseSession session,
    ILogger<DatabaseInitializer> logger) : IDatabaseInitializer
{
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => InitializeAsyncCore(cancellationToken), cancellationToken);

    private async Task InitializeAsyncCore(CancellationToken cancellationToken)
    {
        var stage = "preparazione della cartella dati";
        try
        {
            options.Paths.EnsureDataDirectory();
            stage = "accesso alla sessione dati";
            using var maintenance = session.BeginMaintenance(requireExclusive: false);
            stage = "apertura del database e attivazione WAL";
            var databaseAlreadyExisted = await OpenStoreAsync(cancellationToken);
            using var context = contextFactory.CreateDbContext();
            if (databaseAlreadyExisted)
            {
                stage = "verifica dello schema";
                context.Database.OpenConnection();
                DatabaseSchemaGuard.Validate(context, (SqliteConnection)context.Database.GetDbConnection(), options.DatabasePath);
                context.Database.CloseConnection();
            }
            stage = "lettura delle migrazioni";
            var pendingMigrations = context.Database.GetPendingMigrations().ToArray();
            if (databaseAlreadyExisted && pendingMigrations.Length > 0)
            {
                stage = "accesso esclusivo per aggiornamento";
                session.RequireExclusiveAccess();
                stage = "backup preventivo";
                var backup = await backupService.CreateBeforeMigrationBackupAsync(cancellationToken);

                logger.LogInformation(
                    "Backup preventivo {BackupPath} creato prima di applicare migrations pendenti.",
                    backup.FilePath);
            }

            stage = "applicazione delle migrazioni";
            context.Database.Migrate();

            logger.LogInformation(
                "Database locale inizializzato. Percorso: {DatabasePath}",
                options.DatabasePath);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var failure = new DatabaseInitializationException(options.DatabasePath, exception, stage);
            logger.LogError(
                failure,
                "Errore durante {Stage}. Percorso: {Path}. Codice SQLite esteso: {Code}",
                stage, failure.AffectedPath, failure.ExtendedCode);

            throw failure;
        }
    }

    private async Task<bool> OpenStoreAsync(CancellationToken token)
    {
        var existing = File.Exists(options.DatabasePath);
        // Only retry opening. A backup or migration must never be replayed here.
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!existing && attempt > 0)
                {
                    options.Paths.EnsureDataDirectory();
                    existing = File.Exists(options.DatabasePath);
                }
                if (existing && OperatingSystem.IsWindows())
                {
                    // SQLite may otherwise fall back to a read-only pooled connection.
                    using var handle = File.OpenHandle(options.DatabasePath, FileMode.Open,
                        FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
                }

                using var context = contextFactory.CreateDbContext();
                ConfigureWal(context);
                return existing;
            }
            catch (Exception error) when (attempt < 3 && error is
                SqliteException { SqliteErrorCode: 14 } or
                IOException { HResult: unchecked((int)0x80070020) }) // ERROR_SHARING_VIOLATION
            {
                logger.LogWarning(error, "Apertura temporaneamente impedita per {Path}. Nuovo tentativo {Attempt}.",
                    options.DatabasePath, attempt + 1);
                await Task.Delay(150 << attempt, token);
            }
        }
    }

    private static void ConfigureWal(RistoManagerDbContext context)
    {
        context.Database.OpenConnection();

        try
        {
            using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = "PRAGMA journal_mode = WAL;";

            var journalMode = Convert.ToString(command.ExecuteScalar());
            if (!string.Equals(journalMode, "wal", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"SQLite non ha attivato la modalità WAL. Modalità restituita: '{journalMode ?? "<null>"}'.");
            }
        }
        finally
        {
            context.Database.CloseConnection();
        }
    }
}
