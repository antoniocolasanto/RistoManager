using Microsoft.Extensions.DependencyInjection;
using RistoManager.Application.Management;

namespace RistoManager.Documents;

public static class DependencyInjection
{
    public static IServiceCollection AddDocuments(this IServiceCollection services)
    {
        services.AddSingleton<IInvoiceReader, LocalInvoiceReader>();
        return services;
    }
}
