using BarberLoyalty.Web;
using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests;

// A real SQL Server LocalDB database for the tests that need one. It is created with the
// migrations, so they are tested too, and deleted afterwards. The development database
// is not touched.
public sealed class DatabaseFixture : IAsyncLifetime
{
    private readonly ServiceProvider services;
    private readonly IServiceScope scope;

    public DatabaseFixture()
    {
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database=BarberLoyaltyTests-{Guid.NewGuid():N};" +
            "Trusted_Connection=True;Connect Timeout=60";

        services = new ServiceCollection()
            .AddLogging()
            .AddBarberLoyalty(connectionString)
            .BuildServiceProvider();
        scope = services.CreateScope();
    }

    // Use one context per "request", the way the app does.
    public ApplicationDbContext CreateContext(params IInterceptor[] interceptors)
    {
        var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>();

        return new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>(options)
            .AddInterceptors(interceptors)
            .Options);
    }

    public async Task InitializeAsync()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using (var db = CreateContext())
        {
            await db.Database.EnsureDeletedAsync();
        }

        scope.Dispose();
        await services.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "Database";
}
