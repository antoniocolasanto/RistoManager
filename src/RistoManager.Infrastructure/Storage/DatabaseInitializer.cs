using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RistoManager.Application.Persistence;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace RistoManager.Infrastructure.Storage;

public sealed class DatabaseInitializer(
    IDbContextFactory<RistoManagerDbContext> contextFactory,
    SqliteDatabaseOptions options,
    ILogger<DatabaseInitializer> logger) : IDatabaseInitializer
{
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        Task.Run(Initialize, cancellationToken);

    private void Initialize()
    {
        try
        {
            options.Paths.EnsureDataDirectory();

            using var context = contextFactory.CreateDbContext();
            ConfigureWal(context);
            context.Database.Migrate();

            logger.LogInformation(
                "Database locale inizializzato. Percorso: {DatabasePath}",
                options.DatabasePath);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Inizializzazione del database locale non riuscita. Percorso: {DatabasePath}",
                options.DatabasePath);

            throw new DatabaseInitializationException(options.DatabasePath, exception);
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
