using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RistoManager.Infrastructure.Storage;

internal static class DatabaseSchemaGuard
{
    // A legitimate older database must have an uninterrupted prefix of the known migration chain.
    public static void Validate(RistoManagerDbContext context, SqliteConnection connection, string path)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId";
        var applied = new List<string>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) applied.Add(reader.GetString(0));

        var migrations = context.GetService<IMigrationsAssembly>();
        if (applied.Count == 0 || !migrations.Migrations.Keys.Order(StringComparer.Ordinal)
                .Take(applied.Count).SequenceEqual(applied, StringComparer.Ordinal))
            throw new DatabaseBackupException("Cronologia delle migrazioni incompleta o incompatibile con questa versione.", path);

        command.CommandText = "SELECT count(*) FROM sqlite_schema WHERE type IN ('trigger', 'view')";
        if ((long)command.ExecuteScalar()! != 0)
            throw new DatabaseBackupException("Il database contiene viste o trigger non previsti da RistoManager.", path);

        // Use the model of the recorded version, including when restoring an earlier release.
        var version = migrations.CreateMigration(migrations.Migrations[applied[^1]], context.Database.ProviderName!);
        command.CommandText = """
            SELECT t.name, c.name FROM sqlite_schema t, pragma_table_info(t.name) c
            WHERE t.type = 'table'
            """;
        var columns = new HashSet<(string Table, string Column)>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) columns.Add((reader.GetString(0), reader.GetString(1)));
        foreach (var entity in version.TargetModel.GetEntityTypes())
        {
            if (StoreObjectIdentifier.Create(entity, StoreObjectType.Table) is not { } table) continue;
            foreach (var property in entity.GetProperties())
            {
                if (property.GetColumnName(table) is { } column && !columns.Contains((table.Name, column)))
                    throw new DatabaseBackupException("Il database è incompleto. Mancano tabelle o colonne della versione dichiarata.", path);
            }
        }
    }
}
