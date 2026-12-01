using Microsoft.Extensions.DependencyInjection;
using TuneUp.Application.Auth;

namespace TuneUp.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAuthService, AuthService>();

        return services;
    }
}
