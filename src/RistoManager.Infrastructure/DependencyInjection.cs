using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Persistence;
using RistoManager.Application.Management;
using RistoManager.Infrastructure.Storage;

namespace RistoManager.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        SqliteDatabaseOptions? databaseOptions = null,
        DatabaseBackupSettings? backupSettings = null)
    {
        var options = (databaseOptions ?? SqliteDatabaseOptions.ForCommonApplicationData()).Validate();
        var backups = (backupSettings ?? DatabaseBackupSettings.Default).Validate();

        services.AddSingleton(options);
        services.AddSingleton(backups);
        services.AddSingleton<DatabaseSession>();
        services.AddSingleton(new SqliteConnectionInterceptor(options));
        services.AddDbContextFactory<RistoManagerDbContext>((serviceProvider, optionsBuilder) =>
            SqliteDatabaseConfiguration.Configure(
                optionsBuilder,
                options,
                serviceProvider.GetRequiredService<SqliteConnectionInterceptor>()));
        services.AddSingleton<IDatabaseBackupService, SqliteDatabaseBackupService>();
        services.AddSingleton<IInventoryDataStore, SqliteInventoryDataStore>();
        services.AddSingleton<IRecipeDataStore, SqliteRecipeDataStore>();
        services.AddSingleton<IMenuDataStore, SqliteMenuDataStore>();
        services.AddSingleton<IInvoiceStore, SqliteInvoiceStore>();
        services.AddSingleton<IExpenseStore, SqliteExpenseStore>();
        services.AddSingleton<IReportStore, SqliteReportStore>();
        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();

        return services;
    }
}
