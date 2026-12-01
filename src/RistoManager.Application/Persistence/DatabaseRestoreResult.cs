namespace RistoManager.Application.Persistence;

public sealed record DatabaseRestoreResult(
    string RestoredFromPath,
    string SafetyBackupPath,
    DateTimeOffset RestoredAtUtc);
