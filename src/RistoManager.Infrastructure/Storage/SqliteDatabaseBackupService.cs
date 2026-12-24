using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Persistence;
using System.Globalization;

namespace RistoManager.Infrastructure.Storage;

/// <summary>
/// Creates and restores consistent SQLite snapshots without copying an open database file.
/// </summary>
public sealed class SqliteDatabaseBackupService(
    SqliteDatabaseOptions databaseOptions,
    DatabaseBackupSettings settings,
    DatabaseSession session,
    IDbContextFactory<RistoManagerDbContext> contextFactory,
    ILogger<SqliteDatabaseBackupService> logger) : IDatabaseBackupService
{
    private const string ManagedFilePrefix = "ristomanager-";
    private const string ManagedFilePattern = "ristomanager-*.db";
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    private string ManagedBackupDirectory => Path.Combine(databaseOptions.Paths.DataDirectory, "Backups");

    public Task<DatabaseBackupResult> CreateManualBackupAsync(
        string? destinationFilePath = null,
        CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(
            () => CreateBackupCore(DatabaseBackupKind.Manual, destinationFilePath, cancellationToken),
            cancellationToken);

    public Task<DatabaseBackupResult?> CreateScheduledBackupIfDueAsync(
        CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(() =>
        {
            if (!settings.AutomaticEnabled || HasRecentValidManagedBackup())
            {
                return null;
            }

            return CreateBackupCore(DatabaseBackupKind.Automatic, null, cancellationToken);
        }, cancellationToken);

    public Task<DatabaseBackupResult> CreateBeforeMigrationBackupAsync(
        CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(
            () => CreateBackupCore(DatabaseBackupKind.BeforeMigration, null, cancellationToken),
            cancellationToken);

    public Task<DatabaseRestoreResult> RestoreBackupAsync(
        string backupFilePath,
        CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(
            () => RestoreBackupCore(backupFilePath, cancellationToken),
            cancellationToken);

    private async Task<TResult> RunExclusiveAsync<TResult>(
        Func<TResult> operation,
        CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await Task.Run(operation, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private DatabaseBackupResult CreateBackupCore(
        DatabaseBackupKind kind,
        string? destinationFilePath,
        CancellationToken cancellationToken,
        bool rotate = true)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var sourcePath = Path.GetFullPath(databaseOptions.DatabasePath);
        if (!File.Exists(sourcePath))
        {
            throw new DatabaseBackupException(
                "Il database locale non esiste ancora e non può essere copiato.",
                sourcePath);
        }

        var isManaged = string.IsNullOrWhiteSpace(destinationFilePath);
        var timestamp = DateTimeOffset.UtcNow;
        var finalPath = isManaged
            ? Path.Combine(ManagedBackupDirectory, BuildBackupFileName(timestamp, kind))
            : Path.GetFullPath(destinationFilePath!);

        if (string.Equals(sourcePath, finalPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new DatabaseBackupException(
                "La destinazione del backup coincide con il database attivo.",
                finalPath);
        }

        if (!string.Equals(Path.GetExtension(finalPath), ".db", StringComparison.OrdinalIgnoreCase))
        {
            throw new DatabaseBackupException(
                "Il file di backup deve avere estensione .db.",
                finalPath);
        }

        if (File.Exists(finalPath))
        {
            throw new DatabaseBackupException(
                "Esiste già un file nella destinazione selezionata. Scegliere un nome diverso per non sovrascrivere una copia precedente.",
                finalPath);
        }

        var destinationDirectory = Path.GetDirectoryName(finalPath);
        if (string.IsNullOrWhiteSpace(destinationDirectory))
        {
            throw new DatabaseBackupException("La cartella di destinazione non è valida.", finalPath);
        }

        var temporaryPath = Path.Combine(
            destinationDirectory,
            $".partial-{Guid.NewGuid():N}.db");
        var finalFileWasCreated = false;

        try
        {
            Directory.CreateDirectory(destinationDirectory);
            ValidateDatabase(sourcePath);
            CopyDatabase(sourcePath, temporaryPath, SqliteOpenMode.ReadWriteCreate);
            ValidateDatabase(temporaryPath);
            File.Move(temporaryPath, finalPath);
            finalFileWasCreated = true;
            ValidateDatabase(finalPath);

            if (isManaged && rotate)
            {
                EnforceRetention(finalPath);
            }

            var fileInfo = new FileInfo(finalPath);
            var result = new DatabaseBackupResult(finalPath, timestamp, fileInfo.Length, kind);
            logger.LogInformation(
                "Backup SQLite {BackupKind} creato ({BackupSizeBytes} byte).",
                kind,
                result.SizeBytes);
            return result;
        }
        catch (DatabaseBackupException)
        {
            if (finalFileWasCreated)
            {
                DeleteDatabaseAndSidecars(finalPath);
            }

            throw;
        }
        catch (Exception exception)
        {
            if (finalFileWasCreated)
            {
                DeleteDatabaseAndSidecars(finalPath);
            }

            logger.LogError("Creazione backup SQLite non riuscita ({ErrorType}).", exception.GetType().Name);
            throw new DatabaseBackupException(
                $"Non è stato possibile creare il backup in '{finalPath}'. Verificare spazio libero e permessi della destinazione.",
                finalPath,
                exception);
        }
        finally
        {
            DeleteDatabaseAndSidecars(temporaryPath);
        }
    }

    private DatabaseRestoreResult RestoreBackupCore(string backupFilePath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(backupFilePath))
        {
            throw new DatabaseBackupException("Selezionare un file di backup.", backupFilePath);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var sourcePath = Path.GetFullPath(backupFilePath);
        var activePath = Path.GetFullPath(databaseOptions.DatabasePath);

        if (!File.Exists(sourcePath))
        {
            throw new DatabaseBackupException("Il file di backup selezionato non esiste.", sourcePath);
        }

        if (string.Equals(sourcePath, activePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new DatabaseBackupException(
                "Selezionare una copia di backup, non il database attivo.",
                sourcePath);
        }

        // Pin the validated snapshot. A removable source may change or disappear during restore.
        var staging = Path.Combine(databaseOptions.Paths.DataDirectory, $".restore-{Guid.NewGuid():N}.db");
        try
        {
            CopyDatabase(sourcePath, staging, SqliteOpenMode.ReadWriteCreate);
            ValidateDatabase(staging);
            cancellationToken.ThrowIfCancellationRequested();
            using var maintenance = session.BeginMaintenance(requireExclusive: true);
            return RestoreVerifiedSnapshot(staging, sourcePath, activePath, cancellationToken);
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new DatabaseBackupException("Impossibile preparare una copia verificata per il ripristino.", sourcePath, error);
        }
        finally { DeleteDatabaseAndSidecars(staging); }
    }

    private DatabaseRestoreResult RestoreVerifiedSnapshot(string staging, string sourcePath, string activePath,
        CancellationToken cancellationToken)
    {
        var safetyBackup = CreateBackupCore(DatabaseBackupKind.BeforeRestore, null, cancellationToken, rotate: false);
        var activeDatabaseMayHaveChanged = false;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            activeDatabaseMayHaveChanged = true;
            RestoreDatabaseToActive(staging);
            ApplyPendingMigrations(cancellationToken);
            ValidateDatabase(activePath);
            EnforceRetention(safetyBackup.FilePath, sourcePath);

            logger.LogInformation(
                "Database ripristinato. Copia di sicurezza: {SafetyBackupName}.",
                Path.GetFileName(safetyBackup.FilePath));

            return new DatabaseRestoreResult(sourcePath, safetyBackup.FilePath, DateTimeOffset.UtcNow);
        }
        catch (Exception restoreException)
        {
            if (!activeDatabaseMayHaveChanged)
            {
                throw;
            }

            try
            {
                RestoreDatabaseToActive(safetyBackup.FilePath);
                ValidateDatabase(activePath);
            }
            catch (Exception rollbackException)
            {
                logger.LogCritical(
                    rollbackException,
                    "Ripristino e recupero della copia precedente non riusciti. Copia di sicurezza: {SafetyBackupPath}.",
                    safetyBackup.FilePath);
                throw new DatabaseBackupException(
                    $"Il ripristino non è riuscito e il recupero automatico del database corrente è fallito. Conservare la copia di sicurezza '{safetyBackup.FilePath}' e non avviare altre operazioni sul database.",
                    activePath,
                    new AggregateException(restoreException, rollbackException));
            }

            logger.LogError(
                restoreException,
                "Ripristino annullato; database corrente recuperato dalla copia {SafetyBackupPath}.",
                safetyBackup.FilePath);
            throw new DatabaseBackupException(
                $"Il ripristino non è riuscito. Il database precedente è stato recuperato dalla copia '{safetyBackup.FilePath}'.",
                sourcePath,
                restoreException);
        }
    }

    private void ApplyPendingMigrations(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var context = contextFactory.CreateDbContext();
        var pendingMigrations = context.Database.GetPendingMigrations().ToArray();
        if (pendingMigrations.Length == 0)
        {
            return;
        }

        CreateBackupCore(DatabaseBackupKind.BeforeMigration, null, cancellationToken, rotate: false);
        context.Database.Migrate();
    }

    private bool HasRecentValidManagedBackup()
    {
        if (!Directory.Exists(ManagedBackupDirectory))
        {
            return false;
        }

        var interval = TimeSpan.FromHours(settings.AutomaticIntervalHours);
        var now = DateTime.UtcNow;

        foreach (var backupPath in Directory.EnumerateFiles(
                     ManagedBackupDirectory,
                     ManagedFilePattern,
                     SearchOption.TopDirectoryOnly)
                 .Where(IsManagedCopy).OrderByDescending(File.GetLastWriteTimeUtc))
        {
            var fileName = Path.GetFileName(backupPath);
            if (!fileName.Contains("-automatic-", StringComparison.OrdinalIgnoreCase)
                && !fileName.Contains("-manual-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var age = now - File.GetLastWriteTimeUtc(backupPath);
            if (age < TimeSpan.Zero || age > interval)
            {
                continue;
            }

            try
            {
                ValidateDatabase(backupPath);
                return true;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "La copia recente {BackupPath} non è valida; verrà creata una nuova copia automatica.",
                    backupPath);
            }
        }

        return false;
    }

    private static bool IsManagedCopy(string path)
    {
        var parts = Path.GetFileNameWithoutExtension(path).Split('-');
        return parts.Length == 5 && parts[0] == "ristomanager"
            && DateTime.TryParseExact(parts[1] + parts[2], "yyyyMMddHHmmssfff'Z'",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && parts[3] is "manual" or "automatic" or "beforemigration" or "beforerestore"
            && Guid.TryParseExact(parts[4], "N", out _)
            && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    }

    private void EnforceRetention(string currentBackupPath, string? restoreSource = null)
    {
        try
        {
            var backups = Directory.EnumerateFiles(
                    ManagedBackupDirectory,
                    ManagedFilePattern,
                    SearchOption.TopDirectoryOnly)
                .Where(IsManagedCopy)
                .OrderByDescending(p => string.Equals(p, currentBackupPath, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(p => string.Equals(p, restoreSource, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(File.GetLastWriteTimeUtc)
                .ToArray();

            foreach (var oldBackup in backups.Skip(settings.RetentionCount))
            {
                if (string.Equals(oldBackup, currentBackupPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    File.Delete(oldBackup);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(exception, "Impossibile rimuovere la vecchia copia {BackupPath}.", oldBackup);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Rotazione backup non riuscita in {BackupDirectory}.", ManagedBackupDirectory);
        }
    }

    private void ValidateDatabase(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
        {
            throw new DatabaseBackupException("Il file non contiene un database SQLite valido.", path);
        }

        try
        {
            using var connection = CreateConnection(path, SqliteOpenMode.ReadOnly);
            connection.Open();
            ExecutePragma(connection, "PRAGMA trusted_schema = OFF;");

            using (var integrityCommand = connection.CreateCommand())
            {
                integrityCommand.CommandText = "PRAGMA integrity_check;";
                using var reader = integrityCommand.ExecuteReader();
                var resultCount = 0;
                while (reader.Read())
                {
                    resultCount++;
                    var result = reader.GetString(0);
                    if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new DatabaseBackupException(
                            $"Il controllo d'integrità SQLite ha rilevato un problema: {result}",
                            path);
                    }
                }

                if (resultCount == 0)
                {
                    throw new DatabaseBackupException("Il controllo d'integrità SQLite non ha prodotto un esito.", path);
                }
            }

            using (var foreignKeyCommand = connection.CreateCommand())
            {
                foreignKeyCommand.CommandText = "PRAGMA foreign_key_check;";
                using var reader = foreignKeyCommand.ExecuteReader();
                if (reader.Read())
                {
                    throw new DatabaseBackupException(
                        "Il database contiene una violazione di integrità delle chiavi esterne.",
                        path);
                }
            }

            using var context = contextFactory.CreateDbContext();
            DatabaseSchemaGuard.Validate(context, connection, path);
        }
        catch (DatabaseBackupException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new DatabaseBackupException(
                $"Non è stato possibile verificare il database SQLite '{path}'.",
                path,
                exception);
        }
    }

    private void CopyDatabase(string sourcePath, string destinationPath, SqliteOpenMode destinationMode)
    {
        using var source = CreateConnection(sourcePath, SqliteOpenMode.ReadOnly);
        using var destination = CreateConnection(destinationPath, destinationMode);
        OpenBackupConnection(source, sourcePath);
        OpenBackupConnection(destination, destinationPath);
        ExecutePragma(destination, "PRAGMA synchronous = FULL;");
        ExecutePragma(destination, $"PRAGMA busy_timeout = {databaseOptions.BusyTimeoutSeconds * 1_000};");
        source.BackupDatabase(destination);

        if (destinationMode == SqliteOpenMode.ReadWriteCreate)
        {
            ExecutePragma(destination, "PRAGMA wal_checkpoint(TRUNCATE);");
            using var journalModeCommand = destination.CreateCommand();
            journalModeCommand.CommandText = "PRAGMA journal_mode = DELETE;";
            var journalMode = Convert.ToString(journalModeCommand.ExecuteScalar());
            if (!string.Equals(journalMode, "delete", StringComparison.OrdinalIgnoreCase))
            {
                throw new DatabaseBackupException(
                    "Non è stato possibile consolidare la copia in un singolo file SQLite.",
                    destinationPath);
            }
        }
    }

    private static void OpenBackupConnection(SqliteConnection connection, string path)
    {
        try
        {
            connection.Open();
        }
        catch (SqliteException error)
        {
            throw new DatabaseBackupException($"Impossibile aprire '{path}' per la copia SQLite.", path, error);
        }
    }

    private void RestoreDatabaseToActive(string sourcePath)
    {
        databaseOptions.ClearPool();
        CopyDatabase(sourcePath, databaseOptions.DatabasePath, SqliteOpenMode.ReadWrite);
        databaseOptions.ClearPool();

        using var connection = CreateConnection(databaseOptions.DatabasePath, SqliteOpenMode.ReadWrite);
        connection.Open();
        ExecutePragma(connection, "PRAGMA journal_mode = WAL;");
        ExecutePragma(connection, "PRAGMA synchronous = FULL;");
        ExecutePragma(connection, $"PRAGMA busy_timeout = {databaseOptions.BusyTimeoutSeconds * 1_000};");
    }

    private SqliteConnection CreateConnection(string path, SqliteOpenMode mode)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = mode,
            ForeignKeys = true,
            DefaultTimeout = databaseOptions.BusyTimeoutSeconds,
            Pooling = false
        }.ToString();

        return new SqliteConnection(connectionString);
    }

    private static void ExecutePragma(SqliteConnection connection, string commandText)
    {
        using var command = connection.CreateCommand();
        command.CommandText = commandText;
        command.ExecuteNonQuery();
    }

    private static void DeleteDatabaseAndSidecars(string path)
    {
        foreach (var candidate in new[] { path, $"{path}-wal", $"{path}-shm", $"{path}-journal" })
        {
            try
            {
                if (File.Exists(candidate))
                {
                    File.Delete(candidate);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Cleanup is best effort; the original operation's exception remains authoritative.
            }
        }
    }

    private static string BuildBackupFileName(DateTimeOffset createdAtUtc, DatabaseBackupKind kind)
    {
        var timestamp = createdAtUtc.UtcDateTime.ToString("yyyyMMdd-HHmmssfff'Z'", CultureInfo.InvariantCulture);
        return $"{ManagedFilePrefix}{timestamp}-{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}.db";
    }
}
