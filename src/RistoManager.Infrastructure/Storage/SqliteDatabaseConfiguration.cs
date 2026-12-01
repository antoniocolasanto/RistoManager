using Microsoft.EntityFrameworkCore;

namespace RistoManager.Infrastructure.Storage;

public static class SqliteDatabaseConfiguration
{
    public static void Configure(
        DbContextOptionsBuilder optionsBuilder,
        SqliteDatabaseOptions options,
        SqliteConnectionInterceptor connectionInterceptor)
    {
        options.Validate();

        optionsBuilder
            .UseSqlite(options.ConnectionString)
            .AddInterceptors(connectionInterceptor);
    }
}
