using System;

namespace RistoManager.Infrastructure.Storage;

public sealed class DatabaseInitializationException : Exception
{
    public DatabaseInitializationException(string databasePath, Exception innerException,
        string stage = "inizializzazione")
        : base($"Errore durante {stage} del database locale in '{databasePath}'.", innerException)
    {
        DatabasePath = databasePath;
        Stage = stage;
        AffectedPath = (innerException as DatabaseBackupException)?.FilePath ?? databasePath;
        var cause = innerException.GetBaseException();
        ExtendedCode = (cause as Microsoft.Data.Sqlite.SqliteException)?.SqliteExtendedErrorCode;
        Guidance = cause switch
        {
            _ when innerException is DatabaseBackupException && stage == "accesso esclusivo per aggiornamento"
                => innerException.Message,
            Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 14 } when Directory.Exists(AffectedPath)
                => "Il percorso del file è occupato da una cartella. Verificare il percorso configurato.",
            IOException { HResult: unchecked((int)0x80070020) }
                => "Un altro programma sta usando il file in esclusiva. Chiuderlo e riprovare.",
            UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 14 or 8 }
                => "Verificare il percorso e i permessi di lettura e scrittura sul file e nella cartella.",
            _ => innerException.Message
        };
    }

    public string DatabasePath { get; }
    public string Stage { get; }
    public string AffectedPath { get; }
    public int? ExtendedCode { get; }
    public string Guidance { get; }
}
