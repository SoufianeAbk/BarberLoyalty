using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public sealed record CustomerSummary(string Id, string Name, string Email, int Points);

// The customers as the admin sees them. The admin's own account is not a customer.
public sealed class CustomerService(ApplicationDbContext db, AdminAccount admin)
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

    private IQueryable<ApplicationUser> Customers()
    {
        var adminEmail = admin.Email;
        return adminEmail is null
            ? db.Users.AsNoTracking()
            : db.Users.AsNoTracking().Where(user => user.Email != adminEmail);
    }
}
