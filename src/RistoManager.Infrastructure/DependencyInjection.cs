using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Persistence;
using RistoManager.Infrastructure.Storage;

namespace RistoManager.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        SqliteDatabaseOptions? databaseOptions = null)
    {
        var options = (databaseOptions ?? SqliteDatabaseOptions.ForCommonApplicationData()).Validate();

        services.AddSingleton(options);
        services.AddSingleton(new SqliteConnectionInterceptor(options));
        services.AddDbContextFactory<RistoManagerDbContext>((serviceProvider, optionsBuilder) =>
            SqliteDatabaseConfiguration.Configure(
                optionsBuilder,
                options,
                serviceProvider.GetRequiredService<SqliteConnectionInterceptor>()));
        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();

        return services;
    }
}
