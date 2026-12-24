using Microsoft.Extensions.DependencyInjection;
using RistoManager.Application.Management;

namespace RistoManager.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddTransient<InventoryManagementService>();
        services.AddTransient<RecipeManagementService>();
        services.AddTransient<MenuService>();
        services.AddTransient<InvoiceService>();
        services.AddTransient<ExpenseService>();
        services.AddTransient<ReportService>();
        services.AddTransient<AssistantService>();
        return services;
    }
}
