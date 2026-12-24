using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RistoManager.Application.Persistence;
using RistoManager.Infrastructure;
using RistoManager.Infrastructure.Storage;
using System.Data.Common;
using System.Globalization;

namespace RistoManager.IntegrationTests;

public sealed class SqlitePersistenceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(SqliteDatabaseOptions.MaximumBusyTimeoutSeconds + 1)]
    public void SqliteDatabaseOptions_RejectsBusyTimeoutOutsideSupportedRange(int seconds)
    {
        var options = new SqliteDatabaseOptions(
            new AppDataPaths(Path.GetTempPath()),
            seconds);

        Assert.Throws<ArgumentOutOfRangeException>(() => options.Validate());
    }

    [Fact]
    public async Task InitializeAsync_CreatesAndReopensDatabaseWithMigrationsAppliedOnce()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        var initializer = services.GetRequiredService<IDatabaseInitializer>();

        await initializer.InitializeAsync();

        Assert.True(File.Exists(temporaryStore.Options.DatabasePath));
        var firstAppliedMigrations = GetAppliedMigrations(services);
        Assert.NotEmpty(firstAppliedMigrations);

        await initializer.InitializeAsync();

        Assert.Equal(firstAppliedMigrations, GetAppliedMigrations(services));
        using var reopenedContext = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        Assert.True(reopenedContext.Database.CanConnect());
    }

    [Fact]
    public async Task InitializeAsync_ConfiguresForeignKeysWalBusyTimeoutAndFullDurability()
    {
        using var temporaryStore = new TemporaryStore(busyTimeoutSeconds: 7);
        using var services = CreateServices(temporaryStore.Options);
        await services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();

        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        context.Database.OpenConnection();

        Assert.Equal("wal", ReadTextPragma(context, "journal_mode"));
        Assert.Equal(1, ReadIntegerPragma(context, "foreign_keys"));
        Assert.Equal(0, ReadIntegerPragma(context, "trusted_schema"));
        Assert.Equal(7_000, ReadIntegerPragma(context, "busy_timeout"));
        Assert.Equal(2, ReadIntegerPragma(context, "synchronous"));

        context.Database.ExecuteSqlRaw(
            "CREATE TABLE ForeignKeyParentProbe (Id INTEGER NOT NULL PRIMARY KEY);");
        context.Database.ExecuteSqlRaw(
            "CREATE TABLE ForeignKeyChildProbe (Id INTEGER NOT NULL PRIMARY KEY, ParentId INTEGER NOT NULL REFERENCES ForeignKeyParentProbe(Id));");

        var foreignKeyException = Assert.Throws<SqliteException>(
            () => context.Database.ExecuteSqlRaw(
                "INSERT INTO ForeignKeyChildProbe (Id, ParentId) VALUES (1, 99);"));

        Assert.Equal(19, foreignKeyException.SqliteErrorCode); // SQLITE_CONSTRAINT
    }

    [Fact]
    public async Task InitializeAsync_WrapsFilesystemAndSqliteFailuresWithDatabasePath()
    {
        using var temporaryStore = new TemporaryStore();
        var fileAsRoot = Path.Combine(temporaryStore.RootDirectory, "not-a-directory");
        Directory.CreateDirectory(temporaryStore.RootDirectory);
        File.WriteAllText(fileAsRoot, "filesystem test sentinel");
        var options = new SqliteDatabaseOptions(new AppDataPaths(fileAsRoot), 5);
        using var services = CreateServices(options);

        var exception = await Assert.ThrowsAsync<DatabaseInitializationException>(
            () => services.GetRequiredService<IDatabaseInitializer>().InitializeAsync());

        Assert.Equal(options.DatabasePath, exception.DatabasePath);
        Assert.NotNull(exception.InnerException);
    }

    [Fact]
    public async Task SqliteTransactions_RollBackUncommittedChanges()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        await services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();

        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        context.Database.OpenConnection();
        context.Database.ExecuteSqlRaw(
            "CREATE TABLE TransactionProbe (Id INTEGER NOT NULL PRIMARY KEY);");

        using (var transaction = context.Database.BeginTransaction())
        {
            context.Database.ExecuteSqlRaw("INSERT INTO TransactionProbe (Id) VALUES (1);");
            transaction.Rollback();
        }

        using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM TransactionProbe;";
        Assert.Equal(0L, Convert.ToInt64(command.ExecuteScalar()));
    }

    [Fact]
    public void ContextFactory_CreatesDistinctShortLivedContexts()
    {
        using var temporaryStore = new TemporaryStore();
        using var services = CreateServices(temporaryStore.Options);
        var factory = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>();

        using var first = factory.CreateDbContext();
        using var second = factory.CreateDbContext();

        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task SqliteDecimalMapping_RoundTripsAndOrdersHighPrecisionValuesExactly()
    {
        using var temporaryStore = new TemporaryStore();
        temporaryStore.Options.Paths.EnsureDataDirectory();

        var optionsBuilder = new DbContextOptionsBuilder<DecimalProbeContext>();
        SqliteDatabaseConfiguration.Configure(
            optionsBuilder,
            temporaryStore.Options,
            new SqliteConnectionInterceptor(temporaryStore.Options));

        using var context = new DecimalProbeContext(optionsBuilder.Options);
        context.Database.OpenConnection();

        // This probe table exists only in the isolated test database, not in the application model.
        context.Database.ExecuteSqlRaw(
            "CREATE TABLE DecimalProbe (Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, Amount TEXT NOT NULL);");

        const decimal lower = 123.4567890123456788m;
        const decimal middle = 123.4567890123456789m;
        const decimal higher = 123.4567890123456790m;
        context.Amounts.AddRange(
            new DecimalProbe { Amount = higher },
            new DecimalProbe { Amount = lower },
            new DecimalProbe { Amount = middle });
        await context.SaveChangesAsync();

        var storedType = ReadColumnStorageType(context, "Amount");
        var originalCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");
            var orderedValues = await context.Amounts
                .AsNoTracking()
                .OrderBy(value => value.Amount)
                .Select(value => value.Amount)
                .ToListAsync();
            var exactMatch = await context.Amounts
                .AsNoTracking()
                .SingleAsync(value => value.Amount == middle);
            var greaterValues = await context.Amounts
                .AsNoTracking()
                .Where(value => value.Amount > middle)
                .Select(value => value.Amount)
                .ToListAsync();

            // A malformed value is legal in dynamically typed SQLite. The collation must remain total
            // and must not let a managed parse exception escape through SQLite's native callback.
            context.Database.ExecuteSqlRaw(
                "INSERT INTO DecimalProbe (Amount) VALUES ('not-a-decimal');");
            var orderedIds = await context.Amounts
                .AsNoTracking()
                .OrderBy(value => value.Amount)
                .Select(value => value.Id)
                .ToListAsync();

            Assert.Equal("text", storedType);
            Assert.Equal(new[] { lower, middle, higher }, orderedValues);
            Assert.Equal(middle, exactMatch.Amount);
            Assert.Equal(new[] { higher }, greaterValues);
            Assert.Equal(4, orderedIds[^1]);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private static ServiceProvider CreateServices(SqliteDatabaseOptions options)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton<ILogger<DatabaseInitializer>>(NullLogger<DatabaseInitializer>.Instance);
        services.AddSingleton<ILogger<SqliteDatabaseBackupService>>(
            NullLogger<SqliteDatabaseBackupService>.Instance);
        services.AddInfrastructure(options);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static string[] GetAppliedMigrations(IServiceProvider services)
    {
        using var context = services.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>()
            .CreateDbContext();
        return context.Database.GetAppliedMigrations().ToArray();
    }

    private static string ReadTextPragma(RistoManagerDbContext context, string pragma)
    {
        using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = $"PRAGMA {pragma};";
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }

    private static int ReadIntegerPragma(RistoManagerDbContext context, string pragma)
    {
        using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = $"PRAGMA {pragma};";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static string ReadColumnStorageType(DbContext context, string columnName)
    {
        using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = $"SELECT typeof(\"{columnName}\") FROM DecimalProbe LIMIT 1;";
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }

    private sealed class TemporaryStore : IDisposable
    {
        public TemporaryStore(int busyTimeoutSeconds = SqliteDatabaseOptions.DefaultBusyTimeoutSeconds)
        {
            RootDirectory = Path.Combine(Path.GetTempPath(), $"RistoManager-Sqlite-{Guid.NewGuid():N}");
            Options = new SqliteDatabaseOptions(new AppDataPaths(RootDirectory), busyTimeoutSeconds);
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

    private sealed class DecimalProbeContext(DbContextOptions<DecimalProbeContext> options)
        : DbContext(options)
    {
        public DbSet<DecimalProbe> Amounts => Set<DecimalProbe>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<DecimalProbe>().ToTable("DecimalProbe");
            modelBuilder.Entity<DecimalProbe>().Property(value => value.Amount).IsRequired();
        }
    }

    private sealed class DecimalProbe
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
    }
}
