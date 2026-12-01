using Microsoft.Extensions.DependencyInjection;
using TuneUp.Application.Auth;
using TuneUp.Application.Integrations.Spotify;

namespace TuneUp.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ISpotifyConnectionService, SpotifyConnectionService>();

        return services;
    }
}
