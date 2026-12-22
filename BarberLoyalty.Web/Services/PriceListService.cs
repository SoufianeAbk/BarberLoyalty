using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public enum PriceResult
{
    Saved,

    // The list has that name already.
    NameTaken,

    // The list is as long as it can be.
    ListFull,
    NotFound,
}

// The price list of the current shop: its barber keeps it, and its customers see it when they book.
public sealed class PriceListService(ApplicationDbContext db, ICurrentShop currentShop)
{
    // More than any barbershop needs. It keeps the page to book on readable.
    public const int MaxItems = 40;

    // In the order the shop added them.
    public async Task<IReadOnlyList<PriceListItem>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.PriceListItems.AsNoTracking()
            .OrderBy(item => item.Id)
            .ToListAsync(cancellationToken);

    public Task<PriceListItem?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        db.PriceListItems.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task<PriceResult> AddAsync(
        string name, decimal price, CancellationToken cancellationToken = default)
    {
        Check(name, price);
        if (await IsTakenAsync(name, null, cancellationToken))
        {
            return PriceResult.NameTaken;
        }

        if (await db.PriceListItems.CountAsync(cancellationToken) >= MaxItems)
        {
            return PriceResult.ListFull;
        }

        db.PriceListItems.Add(new PriceListItem { ShopId = currentShop.Require(), Name = name, Price = price });
        return await SaveAsync(name, null, cancellationToken);
    }

    public async Task<PriceResult> UpdateAsync(
        int id, string name, decimal price, CancellationToken cancellationToken = default)
    {
        Check(name, price);
        var item = await db.PriceListItems.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (item is null)
        {
            return PriceResult.NotFound;
        }

        if (await IsTakenAsync(name, id, cancellationToken))
        {
            return PriceResult.NameTaken;
        }

        item.Name = name;
        item.Price = price;
        return await SaveAsync(name, id, cancellationToken);
    }

    public async Task<bool> RemoveAsync(int id, CancellationToken cancellationToken = default) =>
        await db.PriceListItems.Where(item => item.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    private async Task<PriceResult> SaveAsync(string name, int? id, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return PriceResult.Saved;
        }
        catch (DbUpdateException)
        {
            // A second tap was just before this one.
            db.ChangeTracker.Clear();
            if (await IsTakenAsync(name, id, cancellationToken))
            {
                return PriceResult.NameTaken;
            }

            throw;
        }
    }

    // Whether another line than this one has the name.
    private Task<bool> IsTakenAsync(string name, int? id, CancellationToken cancellationToken) =>
        db.PriceListItems.AnyAsync(item => item.Name == name && item.Id != id, cancellationToken);

    // The page says what is wrong with what was typed. This is for a mistake in the app.
    private static void Check(string name, decimal price)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, PriceListItem.MaxNameLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(price, PriceListItem.MaxPrice);
    }
}
