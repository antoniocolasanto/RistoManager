namespace RistoManager.Application.Persistence;

public sealed record DatabaseBackupResult(
    string FilePath,
    DateTimeOffset CreatedAtUtc,
    long SizeBytes,
    DatabaseBackupKind Kind);
