namespace RistoManager.Application.Persistence;

public enum DatabaseBackupKind
{
    Manual,
    Automatic,
    BeforeMigration,
    BeforeRestore
}
