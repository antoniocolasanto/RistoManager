using System;
using System.IO;

namespace RistoManager.Infrastructure.Storage;

/// <summary>
/// Resolves the shared application directories without creating them implicitly.
/// </summary>
public sealed class AppDataPaths
{
    public const string ApplicationDirectoryName = "RistoManager";
    public const string DatabaseFileName = "ristomanager.db";

    public AppDataPaths(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        RootDirectory = Path.GetFullPath(rootDirectory);
    }

    public string RootDirectory { get; }
    public string ApplicationDirectory => Path.Combine(RootDirectory, ApplicationDirectoryName);
    public string DataDirectory => Path.Combine(ApplicationDirectory, "Data");
    public string LogDirectory => Path.Combine(ApplicationDirectory, "Logs");
    public string DatabasePath => Path.Combine(DataDirectory, DatabaseFileName);

    public static AppDataPaths FromCommonApplicationData() =>
        new(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

    public void EnsureDataDirectory() => Directory.CreateDirectory(DataDirectory);

    public void EnsureLogDirectory() => Directory.CreateDirectory(LogDirectory);
}
