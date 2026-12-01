using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TuneUp.Infrastructure.Persistence;

namespace TuneUp.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real API in memory against a dedicated test database (never the development one).
/// The database is migrated once before the tests in a class run and dropped afterwards.
/// Override the connection string with the TUNEUP_TEST_CONNECTION environment variable (e.g. in CI).
/// </summary>
public class TuneUpApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string DefaultConnectionString =
        "Server=localhost;Database=TuneUp_Tests;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

    // Test-only key. Real keys come from user-secrets / environment and are never committed.
    private const string TestSigningKey = "integration-tests-signing-key-not-a-real-secret-0123456789";

    /// <summary>
    /// xUnit runs test classes in parallel and each class gets its own factory,
    /// so each factory gets its own database (TuneUp_Tests_xxxxxxxx) to avoid one class dropping another's data.
    /// </summary>
    public string ConnectionString { get; } = CreateUniqueConnectionString();

    private static string CreateUniqueConnectionString()
    {
        var baseConnection = Environment.GetEnvironmentVariable("TUNEUP_TEST_CONNECTION") ?? DefaultConnectionString;
        var builder = new SqlConnectionStringBuilder(baseConnection);
        builder.InitialCatalog = $"{builder.InitialCatalog}_{Guid.NewGuid().ToString("N")[..8]}";
        return builder.ConnectionString;
    }

    /// <summary>Settings every test host needs. Reused by tests that build their own variant of the factory.</summary>
    public static void ApplyTestSettings(IWebHostBuilder builder, string connectionString)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:TuneUp", connectionString);
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        ApplyTestSettings(builder, ConnectionString);

    public async Task InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TuneUpDbContext>();
        await db.Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TuneUpDbContext>();
            await db.Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
    }
}
