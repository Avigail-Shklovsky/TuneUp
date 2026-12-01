using Microsoft.Extensions.DependencyInjection;
using TuneUp.Application.Auth;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Application.Integrations.Sync;

namespace TuneUp.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ISpotifyConnectionService, SpotifyConnectionService>();
        services.AddScoped<SpotifyAccessTokens>();
        services.AddScoped<ISpotifySyncService, SpotifySyncService>();

        return services;
    }
}
