using BarberLoyalty.Web;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Helpers;

// A real SQL Server LocalDB database for the tests that need one. It is created with the
// migrations, so they are tested too, and deleted afterwards. The development database
// is not touched.
public sealed class DatabaseFixture : IAsyncLifetime
{
    private readonly ServiceProvider services;
    private readonly IServiceScope scope;

    public DatabaseFixture()
    {
        ConnectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database=BarberLoyaltyTests-{Guid.NewGuid():N};" +
            "Trusted_Connection=True;Connect Timeout=60";

        services = new ServiceCollection()
            .AddLogging()
            .AddBarberLoyalty(ConnectionString)
            .BuildServiceProvider();
        scope = services.CreateScope();
    }

    public string ConnectionString { get; }

    // Use one context per "request", the way the app does. It is about shop 1, the one the
    // migrations make, unless it is given another current shop.
    public ApplicationDbContext CreateContext(params IInterceptor[] interceptors) =>
        CreateContext(InShop(Shop.FirstId), interceptors);

    // A context that sees the shop data of this current shop, or none while it has none.
    public ApplicationDbContext CreateContext(ICurrentShop currentShop, params IInterceptor[] interceptors)
    {
        var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>();

        return new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>(options)
                .AddInterceptors(interceptors)
                .Options,
            currentShop);
    }

    public static CurrentShop InShop(int shopId)
    {
        var current = new CurrentShop();
        current.Use(shopId);
        return current;
    }

    // One more shop on the same database.
    public async Task<int> AddShopAsync(int pointsNeeded = Shop.DefaultPointsNeeded)
    {
        await using var db = CreateContext();
        var shop = new Shop { Name = "Another shop", PointsNeeded = pointsNeeded, CreatedAt = DateTimeOffset.UtcNow };
        db.Shops.Add(shop);
        await db.SaveChangesAsync();
        return shop.Id;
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
