using Microsoft.Win32.SafeHandles;

namespace RistoManager.Infrastructure.Storage;

/// <summary>Cooperative lock between running instances using the same data directory.</summary>
public sealed class DatabaseSession(SqliteDatabaseOptions options) : IDisposable
{
    private SafeFileHandle? _session;
    private string SessionPath => options.DatabasePath + ".sessions";

    // Holding the gate prevents a new instance joining between the exclusivity check and the restore.
    public IDisposable BeginMaintenance(bool requireExclusive)
    {
        var gate = File.OpenHandle(options.DatabasePath + ".maintenance", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (requireExclusive) RequireExclusiveAccess();
            else Join();
            return gate;
        }
        catch
        {
            gate.Dispose();
            throw;
        }
    }

    // Called only while the maintenance gate is held.
    internal void RequireExclusiveAccess()
    {
        _session?.Dispose();
        _session = null;
        try
        {
            using var check = File.OpenHandle(SessionPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new DatabaseBackupException(
                "Chiudi le altre istanze di RistoManager prima di procedere.", SessionPath, ex);
        }
        finally { Join(); }
    }

    private void Join() => _session ??= File.OpenHandle(SessionPath, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);
    public void Dispose() => _session?.Dispose();
}
