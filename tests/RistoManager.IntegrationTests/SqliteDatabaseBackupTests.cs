using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RistoManager.Application.Persistence;
using RistoManager.Infrastructure;
using RistoManager.Infrastructure.Storage;

namespace RistoManager.IntegrationTests;

public sealed class SqliteDatabaseBackupTests
{
    [Fact]
    public async Task InitializeAsync_ReportsInaccessibleDatabaseAndRecoversAtSamePath()
    {
        using var store = new TemporaryStore();
        using var services = CreateServices(store.Options);
        var path = store.Options.DatabasePath;
        Directory.CreateDirectory(path);
        var failure = await Assert.ThrowsAsync<DatabaseInitializationException>(() => InitializeAsync(services));
        Assert.Equal(14, Assert.IsType<SqliteException>(failure.InnerException).SqliteErrorCode);
        Assert.Equal(path, failure.AffectedPath);
        Assert.Contains("cartella", failure.Guidance);
        Assert.Contains("apertura", failure.Stage);
        Assert.True(Directory.Exists(path));
        Directory.Delete(path);
        await InitializeAsync(services);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task InitializeAsync_RetriesTemporaryCantOpenWithoutSwitchingDatabase()
    {
        using var store = new TemporaryStore();
        var path = store.Options.DatabasePath;
        Directory.CreateDirectory(path);
        var retry = new RetryObserver(() => Directory.Delete(path));
        using var services = CreateServices(store.Options, observer: retry);
        await InitializeAsync(services);
        Assert.Equal(14, Assert.IsType<SqliteException>(retry.FirstFailure).SqliteErrorCode);
        Assert.True(File.Exists(path));
        Assert.Empty(GetManagedBackups(store.Options));
    }

    [Fact]
    public async Task InitializeAsync_MissingBackupDestinationStopsUpgradeUntilRecovered()
    {
        using var store = new TemporaryStore();
        using var services = CreateServices(store.Options);
        store.Options.Paths.EnsureDataDirectory();
        await DowngradeToPersistenceFoundationAsync(services);
        var blocked = Path.Combine(store.Options.Paths.DataDirectory, "Backups");
        File.WriteAllText(blocked, "probe");
        var failure = await Assert.ThrowsAsync<DatabaseInitializationException>(() => InitializeAsync(services));
        Assert.Equal("backup preventivo", failure.Stage);
        Assert.Equal(blocked, Path.GetDirectoryName(failure.AffectedPath));
        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>().CreateDbContext();
        Assert.Single(context.Database.GetAppliedMigrations());
        Assert.Equal("probe", File.ReadAllText(blocked));
        File.Delete(blocked);
        await InitializeAsync(services);
        Assert.Single(GetManagedBackups(store.Options));
        Assert.Empty(context.Database.GetPendingMigrations());
    }

    [Fact]
    public async Task InitializeAsync_ReopensAfterTemporaryExclusiveAccessAndProtectsBaseline()
    {
        if (!OperatingSystem.IsWindows()) return; // Windows file sharing semantics
        using var store = new TemporaryStore();
        using var services = CreateServices(store.Options);
        store.Options.Paths.EnsureDataDirectory();
        await DowngradeToPersistenceFoundationAsync(services);
        CreateProbeRow(services, "baseline");
        store.Options.ClearPool();
        using var held = File.Open(store.Options.DatabasePath, FileMode.Open, FileAccess.Read, FileShare.None);
        var retry = new RetryObserver(held.Dispose);
        using var reopened = CreateServices(store.Options, observer: retry);
        await InitializeAsync(reopened);
        Assert.IsType<IOException>(retry.FirstFailure);
        await InitializeAsync(services);
        Assert.Equal("baseline", ReadProbeRow(Assert.Single(GetManagedBackups(store.Options))));
        Assert.Equal("baseline", ReadProbeRow(store.Options.DatabasePath));
        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>().CreateDbContext();
        Assert.Empty(context.Database.GetPendingMigrations());
    }

    [Fact]
    public async Task CreateManualBackupAsync_CreatesVerifiedSnapshotIncludingUncheckpointedWalData()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);

        using var activeContext = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        activeContext.Database.OpenConnection();
        CreateProbeRow(activeContext, "data-at-backup-time");
        Assert.True(File.Exists($"{temporaryStore.Options.DatabasePath}-wal"));

        var result = await services.GetRequiredService<IDatabaseBackupService>().CreateManualBackupAsync();

        Assert.True(File.Exists(result.FilePath));
        Assert.True(result.SizeBytes > 0);
        Assert.Equal("data-at-backup-time", ReadProbeRow(result.FilePath));
        Assert.False(File.Exists($"{result.FilePath}-wal"));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(result.FilePath)!, "*.partial-*.db"));
    }

    [Fact]
    public async Task CreateScheduledBackupIfDueAsync_CreatesOneCopyAndSkipsWithinInterval()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);
        var backupService = services.GetRequiredService<IDatabaseBackupService>();

        var firstBackup = await backupService.CreateScheduledBackupIfDueAsync();
        var secondBackup = await backupService.CreateScheduledBackupIfDueAsync();

        Assert.NotNull(firstBackup);
        Assert.Equal(DatabaseBackupKind.Automatic, firstBackup.Kind);
        Assert.Null(secondBackup);
    }

    [Fact]
    public async Task CreateScheduledBackupIfDueAsync_DoesNotTreatPreMigrationCopyAsCurrentStateBackup()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);
        var backupService = services.GetRequiredService<IDatabaseBackupService>();

        var migrationBackup = await backupService.CreateBeforeMigrationBackupAsync();
        var scheduledBackup = await backupService.CreateScheduledBackupIfDueAsync();

        Assert.Contains("beforemigration", Path.GetFileName(migrationBackup.FilePath), StringComparison.Ordinal);
        Assert.NotNull(scheduledBackup);
        Assert.Equal(DatabaseBackupKind.Automatic, scheduledBackup.Kind);
    }

    [Fact]
    public async Task CreateManualBackupAsync_SavesToExternalDirectoryWithoutManagingItsRetention()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);
        var externalDirectory = Path.Combine(temporaryStore.RootDirectory, "removable-media");
        var externalFile = Path.Combine(externalDirectory, "ristomanager-manual.db");

        var result = await services.GetRequiredService<IDatabaseBackupService>()
            .CreateManualBackupAsync(externalFile);

        Assert.Equal(Path.GetFullPath(externalFile), result.FilePath);
        Assert.True(File.Exists(externalFile));
        Assert.Empty(GetManagedBackups(temporaryStore.Options));
    }

    [Fact]
    public async Task CreateManualBackupAsync_RotatesManagedCopiesToConfiguredRetentionCount()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(
            temporaryStore.Options,
            new DatabaseBackupSettings(AutomaticEnabled: false, AutomaticIntervalHours: 24, RetentionCount: 2));
        await InitializeAsync(services);
        var backupService = services.GetRequiredService<IDatabaseBackupService>();

        var first = await backupService.CreateManualBackupAsync();
        await Task.Delay(5);
        var second = await backupService.CreateManualBackupAsync();
        await Task.Delay(5);
        var third = await backupService.CreateManualBackupAsync();

        var remaining = GetManagedBackups(temporaryStore.Options);
        Assert.Equal(2, remaining.Length);
        Assert.False(File.Exists(first.FilePath));
        Assert.Contains(second.FilePath, remaining);
        Assert.Contains(third.FilePath, remaining);
    }

    [Fact]
    public async Task RestoreBackupAsync_RestoresSnapshotAndKeepsSafetyCopyOfPreviousDatabase()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);
        CreateProbeRow(services, "before-backup");

        var backup = await services.GetRequiredService<IDatabaseBackupService>().CreateManualBackupAsync();
        UpdateProbeRow(services, "after-backup");

        var result = await services.GetRequiredService<IDatabaseBackupService>()
            .RestoreBackupAsync(backup.FilePath);

        Assert.Equal("before-backup", ReadProbeRow(temporaryStore.Options.DatabasePath));
        Assert.Equal("after-backup", ReadProbeRow(result.SafetyBackupPath));
        Assert.True(File.Exists(result.SafetyBackupPath));
        Assert.Equal(Path.GetFullPath(backup.FilePath), result.RestoredFromPath);
    }

    [Fact]
    public async Task RestoreBackupAsync_AppliesMigrationsMissingFromSelectedBackup()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);
        CreateProbeRow(services, "restored-before-migration");

        await DowngradeToPersistenceFoundationAsync(services);

        var backup = await services.GetRequiredService<IDatabaseBackupService>().CreateManualBackupAsync();
        var restore = await services.GetRequiredService<IDatabaseBackupService>()
            .RestoreBackupAsync(backup.FilePath);

        using var restoredContext = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        Assert.NotEmpty(restoredContext.Database.GetAppliedMigrations());
        Assert.Equal("restored-before-migration", ReadProbeRow(temporaryStore.Options.DatabasePath));
        Assert.True(File.Exists(restore.SafetyBackupPath));
    }

    [Fact]
    public async Task RestoreBackupAsync_RejectsCorruptFileWithoutChangingActiveDatabase()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);
        CreateProbeRow(services, "still-current");
        var corruptFile = Path.Combine(temporaryStore.RootDirectory, "corrupt.db");
        File.WriteAllText(corruptFile, "not a SQLite database");

        await Assert.ThrowsAsync<DatabaseBackupException>(
            () => services.GetRequiredService<IDatabaseBackupService>().RestoreBackupAsync(corruptFile));

        Assert.Equal("still-current", ReadProbeRow(temporaryStore.Options.DatabasePath));
        Assert.Empty(GetManagedBackups(temporaryStore.Options));
    }

    [Fact]
    public async Task InitializeAsync_CreatesSafetyBackupBeforeApplyingPendingMigration()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);

        await DowngradeToPersistenceFoundationAsync(services);

        await InitializeAsync(services);

        using var reopenedContext = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        Assert.NotEmpty(reopenedContext.Database.GetAppliedMigrations());

        var backups = GetManagedBackups(temporaryStore.Options);
        Assert.Contains(backups, path => Path.GetFileName(path).Contains("beforemigration", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InitializeAsync_DoesNotRequireScheduledBackupBeforeTheWindowOpens()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await InitializeAsync(services);

        var backupDirectoryPath = Path.Combine(temporaryStore.Options.Paths.DataDirectory, "Backups");
        File.WriteAllText(backupDirectoryPath, "unavailable until permissions are fixed");

        await InitializeAsync(services);

        Assert.True(File.Exists(temporaryStore.Options.DatabasePath));
        Assert.Empty(Directory.GetFiles(temporaryStore.Options.Paths.DataDirectory, "ristomanager-*.db"));
    }

    [Fact]
    public void DatabaseBackupSettings_RejectsUnsafeRetentionAndIntervals()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DatabaseBackupSettings(true, 0, 30).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DatabaseBackupSettings(true, 24, 1).Validate());
    }

    // Release the obstacle only after the actual failure, independent of scheduler speed.
    private sealed class RetryObserver(Action release) : ILogger<DatabaseInitializer>
    {
        public Exception? FirstFailure { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.Warning || FirstFailure != null || exception == null) return;
            FirstFailure = exception;
            release();
        }
    }

    [Fact]
    public async Task RestoreOldestCopyAtRetentionLimitKeepsSourceSafetyCopyAndUnmanagedFiles()
    {
        using var store = new TemporaryStore();
        using var services = CreateServices(store.Options, new DatabaseBackupSettings(true, 24, 2));
        await InitializeAsync(services);
        var service = services.GetRequiredService<IDatabaseBackupService>();
        CreateProbeRow(services, "original");
        var oldest = await service.CreateManualBackupAsync();
        var directory = Path.GetDirectoryName(oldest.FilePath)!;
        var userFile = Path.Combine(directory, "ristomanager-manual-personale.db");
        File.WriteAllText(userFile, "Da conservare");
        File.SetLastWriteTimeUtc(userFile, DateTime.UtcNow.AddDays(-10));
        UpdateProbeRow(services, "recent");
        await service.CreateManualBackupAsync();
        var result = await service.RestoreBackupAsync(oldest.FilePath);
        Assert.Equal("original", ReadProbeRow(store.Options.DatabasePath));
        Assert.Equal("original", ReadProbeRow(oldest.FilePath));
        Assert.Equal("recent", ReadProbeRow(result.SafetyBackupPath));
        Assert.Equal("Da conservare", File.ReadAllText(userFile));
        Assert.Empty(Directory.GetFiles(store.Options.Paths.DataDirectory, ".restore-*"));
    }

    [Theory]
    [InlineData("DELETE FROM __EFMigrationsHistory")]
    [InlineData("DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%Phase5%'")]
    [InlineData("DROP TABLE Expenses")]
    [InlineData("ALTER TABLE Expenses RENAME COLUMN Amount TO WrongName")]
    [InlineData("CREATE VIEW Unexpected AS SELECT 1")]
    public async Task RestoreRejectsInconsistentButReadableSnapshotsBeforeChangingActiveStore(string change)
    {
        using var store = new TemporaryStore();
        using var services = CreateServices(store.Options);
        await InitializeAsync(services);
        CreateProbeRow(services, "initial");
        var service = services.GetRequiredService<IDatabaseBackupService>();
        var path = Path.Combine(store.RootDirectory, "external.db");
        await service.CreateManualBackupAsync(path);
        UpdateProbeRow(services, "current");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
               { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = change;
            command.ExecuteNonQuery();
        }
        await Assert.ThrowsAsync<DatabaseBackupException>(() => service.RestoreBackupAsync(path));
        Assert.Equal("current", ReadProbeRow(store.Options.DatabasePath));
        Assert.Empty(GetManagedBackups(store.Options));
        Assert.Empty(Directory.GetFiles(store.Options.Paths.DataDirectory, ".restore-*"));
    }

    [Fact]
    public async Task RestoreRequiresOtherInstancesToCloseAndReleasesTheGateAfterFailure()
    {
        using var store = new TemporaryStore();
        using var first = CreateServices(store.Options);
        await InitializeAsync(first);
        CreateProbeRow(first, "saved");
        var backups = first.GetRequiredService<IDatabaseBackupService>();
        var backup = await backups.CreateManualBackupAsync();
        UpdateProbeRow(first, "working");
        using (var second = CreateServices(store.Options))
        {
            await InitializeAsync(second);
            var error = await Assert.ThrowsAsync<DatabaseBackupException>(() => backups.RestoreBackupAsync(backup.FilePath));
            Assert.Contains("altre istanze", error.Message);
            Assert.Equal("working", ReadProbeRow(store.Options.DatabasePath));
        }
        await backups.RestoreBackupAsync(backup.FilePath);
        Assert.Equal("saved", ReadProbeRow(store.Options.DatabasePath));
    }

    [Fact]
    public async Task StartupRefusesIncompleteSchemaWithoutApplyingChanges()
    {
        using var store = new TemporaryStore();
        using var services = CreateServices(store.Options);
        await InitializeAsync(services);
        CreateProbeRow(services, "preserved");
        using var db = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>().CreateDbContext();
        db.Database.ExecuteSqlRaw("DROP TABLE Expenses");
        var error = await Assert.ThrowsAsync<DatabaseInitializationException>(() => InitializeAsync(services));
        Assert.Equal("verifica dello schema", error.Stage);
        Assert.Contains("incompleto", error.Guidance);
        Assert.Equal("preserved", ReadProbeRow(store.Options.DatabasePath));
        Assert.Empty(GetManagedBackups(store.Options));
    }

    [Fact]
    public async Task MigrationWaitsForExclusiveAccessAndCanBeRetried()
    {
        using var store = new TemporaryStore();
        using var next = CreateServices(store.Options);
        using (var previous = CreateServices(store.Options))
        {
            await InitializeAsync(previous);
            await DowngradeToPersistenceFoundationAsync(previous);
            var failure = await Assert.ThrowsAsync<DatabaseInitializationException>(() => InitializeAsync(next));
            Assert.Contains("altre istanze", failure.Guidance);
            Assert.Empty(GetManagedBackups(store.Options));
        }
        await InitializeAsync(next);
        Assert.Single(GetManagedBackups(store.Options));
    }

    private static ServiceProvider CreateServices(
        SqliteDatabaseOptions options,
        DatabaseBackupSettings? backupSettings = null,
        ILogger<DatabaseInitializer>? observer = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(observer ?? NullLogger<DatabaseInitializer>.Instance);
        services.AddSingleton<ILogger<SqliteDatabaseBackupService>>(
            NullLogger<SqliteDatabaseBackupService>.Instance);
        services.AddInfrastructure(options, backupSettings);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static Task InitializeAsync(IServiceProvider services) =>
        services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();

    private static async Task DowngradeToPersistenceFoundationAsync(IServiceProvider services)
    {
        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        await context.GetService<IMigrator>().MigrateAsync("20261127201210_PersistenceFoundation");
    }

    private static string[] GetManagedBackups(SqliteDatabaseOptions options)
    {
        var directory = Path.Combine(options.Paths.DataDirectory, "Backups");
        return Directory.Exists(directory)
            ? Directory.GetFiles(directory, "ristomanager-*.db")
            : [];
    }

    private static void CreateProbeRow(IServiceProvider services, string value)
    {
        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        CreateProbeRow(context, value);
    }

    private static void CreateProbeRow(RistoManagerDbContext context, string value)
    {
        context.Database.ExecuteSqlRaw("CREATE TABLE BackupProbe (Value TEXT NOT NULL);");
        context.Database.ExecuteSqlRaw("INSERT INTO BackupProbe (Value) VALUES ({0});", value);
    }

    private static void UpdateProbeRow(IServiceProvider services, string value)
    {
        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        context.Database.ExecuteSqlRaw("UPDATE BackupProbe SET Value = {0};", value);
    }

    private static string ReadProbeRow(string databasePath)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM BackupProbe;";
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }

    private sealed class TemporaryStore : IDisposable
    {
        public TemporaryStore()
        {
            RootDirectory = Path.Combine(Path.GetTempPath(), $"RistoManager-Backup-{Guid.NewGuid():N}");
            Options = new SqliteDatabaseOptions(new AppDataPaths(RootDirectory), 5);
        }

        public string RootDirectory { get; }
        public SqliteDatabaseOptions Options { get; }

        public void Dispose()
        {
            Options.ClearPool();
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
    }
}
