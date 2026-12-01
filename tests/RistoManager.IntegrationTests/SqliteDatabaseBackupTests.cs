using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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

        using (var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
                   .CreateDbContext())
        {
            context.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory;");
        }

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

        using (var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
                   .CreateDbContext())
        {
            context.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory;");
        }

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

    private static ServiceProvider CreateServices(
        SqliteDatabaseOptions options,
        DatabaseBackupSettings? backupSettings = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton<ILogger<DatabaseInitializer>>(NullLogger<DatabaseInitializer>.Instance);
        services.AddSingleton<ILogger<SqliteDatabaseBackupService>>(
            NullLogger<SqliteDatabaseBackupService>.Instance);
        services.AddInfrastructure(options, backupSettings);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static Task InitializeAsync(IServiceProvider services) =>
        services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();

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
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
    }
}
