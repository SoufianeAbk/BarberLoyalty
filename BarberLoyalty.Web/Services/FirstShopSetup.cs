using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// Gets shop 1, the shop the app started with, ready when the app starts. The migration that made
// it cannot know the settings, so this gives it its name and contact from the Shop settings and
// its barber from Admin:Email, as long as it has none of its own. Running it again changes
// nothing.
public sealed class FirstShopSetup(IServiceScopeFactory scopes, ILogger<FirstShopSetup> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();

        // On a developer's computer the database is updated by hand, so it can be behind.
        if ((await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
        {
            logger.LogWarning(
                "The database is not up to date, so shop 1 was not set up. Run: dotnet ef database update --project BarberLoyalty.Web");
            return;
        }

        // The platform admin can delete a shop, this one too. Then there is nothing to set up.
        if (await db.Shops.SingleOrDefaultAsync(s => s.Id == Shop.FirstId, cancellationToken) is not { } shop)
        {
            return;
        }

        services.GetRequiredService<ICurrentShop>().Use(Shop.FirstId);

        if (shop.Name == Shop.PlaceholderName)
        {
            var settings = services.GetRequiredService<IOptions<ShopOptions>>().Value;
            shop.Name = Setting(settings.Name, Shop.MaxNameLength) ?? shop.Name;
            shop.ContactEmail = Setting(settings.ContactEmail, Shop.MaxContactEmailLength) ?? shop.ContactEmail;
        }

        if (!await db.ShopAdmins.AnyAsync(a => a.ShopId == Shop.FirstId, cancellationToken))
        {
            if (services.GetRequiredService<PlatformAdminAccount>().Email is { } email)
            {
                var barber = services.GetRequiredService<UserManager<ApplicationUser>>().NormalizeEmail(email);
                db.ShopAdmins.Add(new ShopAdmin { ShopId = Shop.FirstId, NormalizedEmail = barber });

                // The migration gave every account a card at shop 1. Whoever runs it is not a customer.
                db.ShopCustomers.RemoveRange(await db.ShopCustomers
                    .Where(member => db.Users.Any(
                        user => user.Id == member.CustomerId && user.NormalizedEmail == barber))
                    .ToListAsync(cancellationToken));
            }
            else
            {
                logger.LogWarning("Shop 1 has no admin yet: set Admin:Email and start the app again.");
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // A setting without the spaces around it, cut to what fits, or null when it is not filled in.
    private static string? Setting(string? value, int maxLength) =>
        value?.Trim() is { Length: > 0 } text ? text[..Math.Min(text.Length, maxLength)] : null;
}
