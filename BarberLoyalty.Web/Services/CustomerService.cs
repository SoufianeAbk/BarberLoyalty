using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public sealed record CustomerSummary(string Id, string Name, string Email, int Points);

// One customer of the current shop with the history of their card there, newest first.
// PointsNeeded and Reward are the program of the shop today (Reward is null for the usual one).
public sealed record CustomerDetails(
    string Id,
    string Name,
    string Email,
    int Points,
    int PointsNeeded,
    string? Reward,
    IReadOnlyList<CardEvent> History);

// The customers of the current shop, as its barber sees them. Whoever runs the shop is not one.
public sealed class CustomerService(
    ApplicationDbContext db,
    ICurrentShop currentShop,
    CardService cards,
    ShopAccess shops,
    UserManager<ApplicationUser> users,
    PlatformAdminAccount platformAdmin,
    SignInCodeStore codes)
{
    // Sorted by name. A search text looks in the names and the email addresses.
    public async Task<IReadOnlyList<CustomerSummary>> ListAsync(
        string? search = null, CancellationToken cancellationToken = default)
    {
        var query = Customers();
        if (search?.Trim() is { Length: > 0 } text)
        {
            query = query.Where(user => user.Name.Contains(text) || user.Email!.Contains(text));
        }

        var customers = await query
            .OrderBy(user => user.Name)
            .ThenBy(user => user.Email)
            .Select(user => new { user.Id, user.Name, user.Email })
            .ToListAsync(cancellationToken);

        // All their histories in two queries, not two per customer.
        var ids = customers.Select(customer => customer.Id).ToList();
        var visits = (await db.Visits.AsNoTracking()
                .Where(visit => ids.Contains(visit.CustomerId))
                .ToListAsync(cancellationToken))
            .ToLookup(visit => visit.CustomerId);
        var adjustments = (await db.PointAdjustments.AsNoTracking()
                .Where(adjustment => ids.Contains(adjustment.CustomerId))
                .ToListAsync(cancellationToken))
            .ToLookup(adjustment => adjustment.CustomerId);

        var pointsNeeded = await cards.GetPointsNeededAsync(cancellationToken);
        return customers
            .Select(customer => new CustomerSummary(
                customer.Id,
                customer.Name,
                customer.Email ?? "",
                LoyaltyCard.Points(visits[customer.Id], adjustments[customer.Id], pointsNeeded)))
            .ToList();
    }

    // Null when the current shop has no customer with this id.
    public async Task<CustomerDetails?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        var customer = await Customers()
            .Where(user => user.Id == id)
            .Select(user => new { user.Id, user.Name, user.Email })
            .SingleOrDefaultAsync(cancellationToken);
        if (customer is null)
        {
            return null;
        }

        var visits = await db.Visits.AsNoTracking()
            .Where(visit => visit.CustomerId == id)
            .ToListAsync(cancellationToken);
        var adjustments = await db.PointAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.CustomerId == id)
            .ToListAsync(cancellationToken);
        var program = await cards.GetProgramAsync(cancellationToken);
        var history = LoyaltyCard.History(visits, adjustments).Reverse().ToList();

        return new CustomerDetails(
            customer.Id,
            customer.Name,
            customer.Email ?? "",
            LoyaltyCard.PointsNow(history.FirstOrDefault(), program.PointsNeeded),
            program.PointsNeeded,
            program.Reward,
            history);
    }

    // Takes a customer out of the current shop: their card there goes, with its visits, point
    // changes and appointments. Their account stays, and so does everything at other shops.
    // False when the shop has no customer with this id.
    public async Task<bool> RemoveFromShopAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!await Customers().AnyAsync(user => user.Id == id, cancellationToken))
        {
            return false;
        }

        for (var attempt = 1; ; attempt++)
        {
            // These queries only find rows of the current shop. One save: all of it goes, or
            // nothing. The membership is read first: when a visit or point change lands after
            // that, saving fails, so none is left behind.
            var membership = await db.ShopCustomers.Where(m => m.CustomerId == id).ToListAsync(cancellationToken);
            db.Appointments.RemoveRange(
                await db.Appointments.Where(a => a.CustomerId == id).ToListAsync(cancellationToken));
            db.Visits.RemoveRange(
                await db.Visits.Where(v => v.CustomerId == id).ToListAsync(cancellationToken));
            db.PointAdjustments.RemoveRange(
                await db.PointAdjustments.Where(a => a.CustomerId == id).ToListAsync(cancellationToken));
            db.ShopCustomers.RemoveRange(membership);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateConcurrencyException) when (attempt < CardService.Attempts)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    // Removes the account for good, as its owner asked. The database removes what every shop had
    // about it: memberships, visits, manual changes and appointments. A sign-in code that was
    // still waiting for the address is forgotten too. False when there is no account with this
    // id, or when it runs a shop or the platform.
    public async Task<bool> DeleteAsync(string id)
    {
        var customer = await users.FindByIdAsync(id);
        if (customer is null
            || platformAdmin.Matches(customer.Email)
            || await shops.RunsAShopAsync(customer.Email))
        {
            return false;
        }

        var result = await users.DeleteAsync(customer);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "The customer could not be deleted: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        if (customer.Email is { } email)
        {
            codes.Forget(users.NormalizeEmail(email));
        }

        return true;
    }

    // The accounts that joined the current shop, except those that run it.
    private IQueryable<ApplicationUser> Customers()
    {
        var shopId = currentShop.Require();
        return db.Users.AsNoTracking().Where(user =>
            db.ShopCustomers.Any(member => member.CustomerId == user.Id)
            && !db.ShopAdmins.Any(
                admin => admin.ShopId == shopId && admin.NormalizedEmail == user.NormalizedEmail));
    }
}
