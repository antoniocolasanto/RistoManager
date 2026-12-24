using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using System.Globalization;

namespace RistoManager.Infrastructure.Storage;

/// <summary>
/// Applies connection-scoped SQLite durability settings to every opened connection.
/// </summary>
public sealed class SqliteConnectionInterceptor : DbConnectionInterceptor
{
    private readonly SqliteDatabaseOptions _options;

    public SqliteConnectionInterceptor(SqliteDatabaseOptions options)
    {
        _options = options.Validate();
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ConfigureConnection(connection);
        ConfigureDecimalComparisons(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ConfigureConnection(connection);
        ConfigureDecimalComparisons(connection);
        return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private void ConfigureConnection(DbConnection connection)
    {
        ExecutePragma(connection, "PRAGMA trusted_schema = OFF;");
        ExecutePragma(connection, "PRAGMA synchronous = FULL;");
        ExecutePragma(connection, $"PRAGMA busy_timeout = {_options.BusyTimeoutSeconds * 1_000};");
    }

    private static void ConfigureDecimalComparisons(DbConnection connection)
    {
        if (connection is not SqliteConnection sqliteConnection)
        {
            return;
        }

        sqliteConnection.CreateCollation("EF_DECIMAL", CompareDecimalText);
        sqliteConnection.CreateFunction<string?, string?, int>(
            "ef_compare",
            CompareDecimalText,
            isDeterministic: true);
    }

    private static void ExecutePragma(DbConnection connection, string commandText)
    {
        using var command = connection.CreateCommand();
        command.CommandText = commandText;
        command.ExecuteNonQuery();
    }

    private static int CompareDecimalText(string? left, string? right)
    {
        var leftIsDecimal = decimal.TryParse(
            left,
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var leftValue);
        var rightIsDecimal = decimal.TryParse(
            right,
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var rightValue);

        if (leftIsDecimal && rightIsDecimal)
        {
            return decimal.Compare(leftValue, rightValue);
        }

        if (leftIsDecimal)
        {
            return -1;
        }

        return rightIsDecimal ? 1 : string.CompareOrdinal(left, right);
    }
}
