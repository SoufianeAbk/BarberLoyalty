using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Hubs;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

// A shop as the platform admin sees it: its name, since when it is switched off (null while it
// is on) and totals. Never who its customers are or what they did.
public sealed record ShopTotals(
    int Id,
    string Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DisabledAt,
    int Customers,
    int Visits,
    int Barbers);

// One shop, with the email addresses of whoever runs it, and where to find and call it, if it
// said so.
public sealed record PlatformShop(ShopTotals Totals, IReadOnlyList<string> Barbers, string? Address, string? Phone);

public enum InviteResult
{
    Invited,

    // The address already runs this shop.
    AlreadyHere,

    // The address runs another shop. Someone runs one shop at most.
    RunsAnotherShop,

    // The shop is switched off. There is nothing to run until it is on again.
    ShopDisabled,
    NoSuchShop,
}

// What switching a shop off did to its agenda: how many appointments of customers were cancelled,
// and for how many of those no email could be sent.
public sealed record DisableResult(int Cancelled, int NotMailed);

// What the platform admin does with shops: see them, add one, say who runs it, switch one off and
// delete it. A shop's customers, settings and agenda are for its barbers only.
public sealed class PlatformShopService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    AdminScreens screens,
    IServiceScopeFactory scopes,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<ShopTotals>> ListAsync(CancellationToken cancellationToken = default) =>
        await TotalsOf(db.Shops).ToListAsync(cancellationToken);

    // Null when there is no shop with this number.
    public async Task<PlatformShop?> FindAsync(int shopId, CancellationToken cancellationToken = default)
    {
        var totals = await TotalsOf(db.Shops.Where(shop => shop.Id == shopId))
            .SingleOrDefaultAsync(cancellationToken);
        if (totals is null)
        {
            return null;
        }

        var barbers = await db.ShopAdmins
            .Where(admin => admin.ShopId == shopId)
            .Select(admin => admin.NormalizedEmail)
            .OrderBy(email => email)
            .ToListAsync(cancellationToken);

        var contact = await db.Shops
            .Where(shop => shop.Id == shopId)
            .Select(shop => new { shop.Address, shop.Phone })
            .SingleAsync(cancellationToken);

        // Stored in capitals, so that any way of typing it matches.
        return new PlatformShop(
            totals, barbers.Select(email => email.ToLowerInvariant()).ToList(), contact.Address, contact.Phone);
    }

    // A new shop with its first barber. It starts with the usual loyalty card, which the barber
    // changes in the settings. ShopId is only filled when the answer is Invited.
    public async Task<(InviteResult Result, int ShopId)> CreateAsync(
        string name, string barberEmail, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var barber = users.NormalizeEmail(barberEmail.Trim());
        if (await db.ShopAdmins.AnyAsync(admin => admin.NormalizedEmail == barber, cancellationToken))
        {
            return (InviteResult.RunsAnotherShop, 0);
        }

        // The shop and its barber, or neither. Written this way because the database may ask to
        // try again (see ServiceRegistration).
        var shopId = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var shop = new Shop { Name = name, CreatedAt = clock.GetUtcNow() };
            db.Shops.Add(shop);
            await db.SaveChangesAsync(cancellationToken);
            db.ShopAdmins.Add(new ShopAdmin { ShopId = shop.Id, NormalizedEmail = barber });
            await db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return shop.Id;
        });

        return (InviteResult.Invited, shopId);
    }

    // Lets someone run a shop. They need no account yet: they sign in with this address.
    public async Task<InviteResult> InviteAsync(int shopId, string email, CancellationToken cancellationToken = default)
    {
        var shop = await db.Shops.AsNoTracking().SingleOrDefaultAsync(s => s.Id == shopId, cancellationToken);
        if (shop is null)
        {
            return InviteResult.NoSuchShop;
        }

        if (shop.IsDisabled)
        {
            return InviteResult.ShopDisabled;
        }

        var barber = users.NormalizeEmail(email.Trim());
        var runs = await db.ShopAdmins
            .Where(admin => admin.NormalizedEmail == barber)
            .Select(admin => admin.ShopId)
            .ToListAsync(cancellationToken);
        if (runs.Contains(shopId))
        {
            return InviteResult.AlreadyHere;
        }

        if (runs.Count > 0)
        {
            return InviteResult.RunsAnotherShop;
        }

        db.ShopAdmins.Add(new ShopAdmin { ShopId = shopId, NormalizedEmail = barber });
        await db.SaveChangesAsync(cancellationToken);
        return InviteResult.Invited;
    }

    // Takes away someone's right to run a shop. It works at once: their next request is refused,
    // and their live screens are closed. Their account stays. False when they did not run it.
    public async Task<bool> RemoveAdminAsync(int shopId, string email)
    {
        var barber = users.NormalizeEmail(email.Trim());
        var row = await db.ShopAdmins.SingleOrDefaultAsync(
            admin => admin.ShopId == shopId && admin.NormalizedEmail == barber);
        if (row is null)
        {
            return false;
        }

        db.ShopAdmins.Remove(row);
        await db.SaveChangesAsync();

        // Only now: a screen that connects from here on is refused.
        if (await db.Users.Where(user => user.NormalizedEmail == barber).Select(user => user.Id)
            .SingleOrDefaultAsync() is { } account)
        {
            screens.CloseAllOf(account);
        }

        return true;
    }

    // Switches a shop off. Its barbers lose access at once, also on the screens they have open,
    // customers cannot scan or book there, and the appointments still to come are cancelled by
    // email. Everything else is kept. Null when there is no such shop, or it is off already.
    public async Task<DisableResult?> DisableAsync(int shopId)
    {
        DateTimeOffset? now = clock.GetUtcNow();
        var switched = await db.Shops
            .Where(shop => shop.Id == shopId && shop.DisabledAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(shop => shop.DisabledAt, now));
        if (switched == 0)
        {
            return null;
        }

        // Only now: a screen that connects from here on is refused.
        var barbers = await (
            from admin in db.ShopAdmins
            where admin.ShopId == shopId
            join user in db.Users on admin.NormalizedEmail equals user.NormalizedEmail
            select user.Id).ToListAsync();
        foreach (var account in barbers)
        {
            screens.CloseAllOf(account);
        }

        // The agenda is the shop's own data, so it is handled by services that are about that shop.
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentShop>().Use(shopId);
        var (cancelled, notMailed) =
            await scope.ServiceProvider.GetRequiredService<BookingService>().CancelAllUpcomingAsync();
        return new DisableResult(cancelled, notMailed);
    }

    // Switches a shop on again, with everything it had. What was cancelled stays cancelled. False
    // when there is no such shop, or it is on.
    public async Task<bool> EnableAsync(int shopId) =>
        await db.Shops
            .Where(shop => shop.Id == shopId && shop.DisabledAt != null)
            .ExecuteUpdateAsync(set => set.SetProperty(shop => shop.DisabledAt, (DateTimeOffset?)null)) > 0;

    // Erases a shop for good, with everything that is its own: the cards its customers have there
    // with their visits and point changes, its agenda, its settings and who runs it. Accounts
    // stay, and so do their cards at other shops. Only a shop that is switched off can go. False
    // when there is no such shop, or it is on.
    public async Task<bool> DeleteAsync(int shopId) =>
        // All of it or nothing. Written this way because the database may ask to try again (see
        // ServiceRegistration).
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();

            // Changes nothing, but holds the shop until the end: it cannot be switched on halfway.
            var off = await db.Shops
                .Where(shop => shop.Id == shopId && shop.DisabledAt != null)
                .ExecuteUpdateAsync(set => set.SetProperty(shop => shop.DisabledAt, shop => shop.DisabledAt));
            if (off == 0)
            {
                return false;
            }

            // Across shops on purpose: this request is about no shop, and every line names the one
            // that goes. A visit points to its code, so the visits go before the codes.
            await db.Visits.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.VisitTokens.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.PointAdjustments.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.ShopCustomers.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.Appointments.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.BarberLeaves.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.Barbers.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.PriceListItems.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.OpeningHours.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.ClosedDays.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.BookingSettings.IgnoreQueryFilters().Where(row => row.ShopId == shopId).ExecuteDeleteAsync();
            await db.ShopAdmins.Where(admin => admin.ShopId == shopId).ExecuteDeleteAsync();
            await db.Shops.Where(shop => shop.Id == shopId).ExecuteDeleteAsync();

            await transaction.CommitAsync();
            return true;
        });

    private IQueryable<ShopTotals> TotalsOf(IQueryable<Shop> shops) =>
        // Across shops on purpose, and only to count them: how many, never who.
        shops.IgnoreQueryFilters()
            .OrderBy(shop => shop.Id)
            .Select(shop => new ShopTotals(
                shop.Id,
                shop.Name,
                shop.CreatedAt,
                shop.DisabledAt,
                // Whoever runs a shop is not one of its customers.
                db.ShopCustomers.Count(member => member.ShopId == shop.Id
                    && !db.Users.Any(user => user.Id == member.CustomerId
                        && db.ShopAdmins.Any(
                            admin => admin.ShopId == shop.Id && admin.NormalizedEmail == user.NormalizedEmail))),
                db.Visits.Count(visit => visit.ShopId == shop.Id),
                db.ShopAdmins.Count(admin => admin.ShopId == shop.Id)));
}
