using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;
using TuneUp.Application.Auth;
using TuneUp.Application.Common;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Infrastructure.Auth;
using TuneUp.Infrastructure.Integrations.Spotify;
using TuneUp.Infrastructure.Security;
using TuneUp.Infrastructure.Persistence;
using TuneUp.Infrastructure.Persistence.Repositories;

namespace TuneUp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("TuneUp")
            ?? throw new InvalidOperationException("Connection string 'TuneUp' is not configured.");

        services.AddDbContext<TuneUpDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));

        services.AddHealthChecks()
            .AddDbContextCheck<TuneUpDbContext>("database");

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        // Encryption for OAuth tokens and flow state. Keys live in the default per-user store in development.
        // TODO (deployment): persist keys somewhere shared and durable, or every restart/instance loses access to stored tokens.
        services.AddDataProtection().SetApplicationName("TuneUp");
        services.AddSingleton<IDataSealer, DataSealer>();

        // Spotify is optional: if credentials are missing the API still starts and the connect endpoints answer 503.
        services.AddOptions<SpotifyOptions>().Bind(configuration.GetSection(SpotifyOptions.SectionName));
        services.AddHttpClient<ISpotifyAuthClient, SpotifyAuthClient>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<IExternalAccountRepository, ExternalAccountRepository>();

        return services;
    }
}
