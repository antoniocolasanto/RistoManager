namespace RistoManager.Infrastructure.Storage;

public sealed class DatabaseBackupException : Exception
{
    public DatabaseBackupException(string message, string? filePath, Exception? innerException = null)
        : base(message, innerException)
    {
        FilePath = filePath;
    }

    public string? FilePath { get; }
}
