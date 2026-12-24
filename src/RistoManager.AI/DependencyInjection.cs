using Microsoft.Extensions.DependencyInjection;
using RistoManager.Application.Management;

namespace RistoManager.AI;

public static class DependencyInjection
{
    public static IServiceCollection AddAI(this IServiceCollection services)
    {
        services.AddSingleton<ILocalAssistant>(_ => CreateLocalClient());
        return services;
    }

    public static OllamaClient CreateLocalClient() =>
        new(new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(4)
        }) { Timeout = Timeout.InfiniteTimeSpan });
}
