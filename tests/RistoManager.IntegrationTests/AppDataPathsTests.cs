using RistoManager.Infrastructure.Storage;

namespace RistoManager.IntegrationTests;

public sealed class AppDataPathsTests
{
    [Fact]
    public void Paths_AreResolvedUnderTheProvidedRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"RistoManager-{Guid.NewGuid():N}");
        var paths = new AppDataPaths(root);

        Assert.Equal(Path.GetFullPath(root), paths.RootDirectory);
        Assert.Equal(Path.Combine(root, "RistoManager", "Data"), paths.DataDirectory);
        Assert.Equal(Path.Combine(root, "RistoManager", "Logs"), paths.LogDirectory);
        Assert.Equal(
            Path.Combine(root, "RistoManager", "Data", "ristomanager.db"),
            paths.DatabasePath);
        Assert.False(File.Exists(paths.DatabasePath));
    }

    [Fact]
    public void EnsureLogDirectory_CreatesOnlyTheLogDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"RistoManager-{Guid.NewGuid():N}");

        try
        {
            var paths = new AppDataPaths(root);
            paths.EnsureLogDirectory();

            Assert.True(Directory.Exists(paths.LogDirectory));
            Assert.False(Directory.Exists(paths.DataDirectory));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void EnsureDataDirectory_CreatesTheDataDirectoryWithoutCreatingADatabase()
    {
        var root = Path.Combine(Path.GetTempPath(), $"RistoManager-{Guid.NewGuid():N}");

        try
        {
            var paths = new AppDataPaths(root);
            paths.EnsureDataDirectory();

            Assert.True(Directory.Exists(paths.DataDirectory));
            Assert.False(File.Exists(paths.DatabasePath));
            Assert.False(Directory.Exists(paths.LogDirectory));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void Constructor_RejectsANullRoot()
    {
        Assert.Throws<ArgumentNullException>(() => new AppDataPaths(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsAnEmptyRoot(string root)
    {
        Assert.Throws<ArgumentException>(() => new AppDataPaths(root));
    }
}
