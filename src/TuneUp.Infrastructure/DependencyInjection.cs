using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TuneUp.Infrastructure.Persistence;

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

        return services;
    }
}
