using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public sealed record CustomerSummary(string Id, string Name, string Email, int Points);

// One customer with the history of their card, newest first.
public sealed record CustomerDetails(
    string Id, string Name, string Email, int Points, IReadOnlyList<CardEvent> History);

// The customers as the admin sees them. The admin's own account is not a customer.
public sealed class CustomerService(
    ApplicationDbContext db, UserManager<ApplicationUser> users, AdminAccount admin, SignInCodeStore codes)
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

        return customers
            .Select(customer => new CustomerSummary(
                customer.Id,
                customer.Name,
                customer.Email ?? "",
                LoyaltyCard.Points(visits[customer.Id], adjustments[customer.Id])))
            .ToList();
    }

    // Null when there is no customer with this id.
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
        var history = LoyaltyCard.History(visits, adjustments).Reverse().ToList();

        return new CustomerDetails(
            customer.Id,
            customer.Name,
            customer.Email ?? "",
            history.FirstOrDefault()?.PointsAfter ?? 0,
            history);
    }

    // Removes the account for good. The database removes the visits and manual changes with it,
    // and a sign-in code that was still waiting for the address is forgotten too.
    // False when there is no customer with this id. Both the customer and the admin delete
    // accounts through this, so the same data goes either way.
    public async Task<bool> DeleteAsync(string id)
    {
        var customer = await users.FindByIdAsync(id);
        if (customer is null || admin.Matches(customer.Email))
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

    private IQueryable<ApplicationUser> Customers()
    {
        var adminEmail = admin.Email;
        return adminEmail is null
            ? db.Users.AsNoTracking()
            : db.Users.AsNoTracking().Where(user => user.Email != adminEmail);
    }
}
