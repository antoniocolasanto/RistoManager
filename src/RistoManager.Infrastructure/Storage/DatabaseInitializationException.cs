using System;

namespace RistoManager.Infrastructure.Storage;

public sealed class DatabaseInitializationException : Exception
{
    public DatabaseInitializationException(string databasePath, Exception innerException)
        : base($"Impossibile inizializzare il database locale in '{databasePath}'.", innerException)
    {
        DatabasePath = databasePath;
    }

    public string DatabasePath { get; }
}
