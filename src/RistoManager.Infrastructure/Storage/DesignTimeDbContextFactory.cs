using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using System;
using System.IO;

namespace RistoManager.Infrastructure.Storage;

/// <summary>
/// Creates a context for EF tooling without reading or creating the restaurant's database.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<RistoManagerDbContext>
{
    public RistoManagerDbContext CreateDbContext(string[] args)
    {
        var designRoot = Path.Combine(
            Path.GetTempPath(),
            AppDataPaths.ApplicationDirectoryName,
            "EfDesign");
        var options = new SqliteDatabaseOptions(
            new AppDataPaths(designRoot),
            SqliteDatabaseOptions.DefaultBusyTimeoutSeconds);
        var optionsBuilder = new DbContextOptionsBuilder<RistoManagerDbContext>();

        SqliteDatabaseConfiguration.Configure(
            optionsBuilder,
            options,
            new SqliteConnectionInterceptor(options));

        return new RistoManagerDbContext(optionsBuilder.Options);
    }
}
