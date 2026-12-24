using Microsoft.Data.Sqlite;
using System;

namespace RistoManager.Infrastructure.Storage;

/// <summary>
/// Validated settings for the local SQLite database.
/// </summary>
public sealed record SqliteDatabaseOptions(AppDataPaths Paths, int BusyTimeoutSeconds)
{
    public const int DefaultBusyTimeoutSeconds = 5;
    public const int MaximumBusyTimeoutSeconds = 120;

    public string DatabasePath => Paths.DatabasePath;

    public string ConnectionString
    {
        get
        {
            Validate();

            return new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                ForeignKeys = true,
                DefaultTimeout = BusyTimeoutSeconds,
                Pooling = true
            }.ToString();
        }
    }

    // Clearing every pool can trigger a WAL checkpoint in an unrelated store during its backup.
    public void ClearPool()
    {
        using var connection = new SqliteConnection(ConnectionString);
        SqliteConnection.ClearPool(connection);
    }

    public static SqliteDatabaseOptions ForCommonApplicationData(int busyTimeoutSeconds = DefaultBusyTimeoutSeconds) =>
        new(AppDataPaths.FromCommonApplicationData(), busyTimeoutSeconds);

    public SqliteDatabaseOptions Validate()
    {
        ArgumentNullException.ThrowIfNull(Paths);

        if (BusyTimeoutSeconds is < 1 or > MaximumBusyTimeoutSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(BusyTimeoutSeconds),
                BusyTimeoutSeconds,
                $"Il timeout SQLite deve essere compreso tra 1 e {MaximumBusyTimeoutSeconds} secondi.");
        }

        return this;
    }
}
