using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

// What a barbershop says about itself when it asks to join.
public sealed record ShopDetails(string Name, string Address, string Phone);

// A request that waits for an answer, with who sent it, as the platform admin sees it.
public sealed record OpenShopRequest(
    int Id,
    string ShopName,
    string Address,
    string Phone,
    string ApplicantName,
    string ApplicantEmail,
    string Language,
    DateTimeOffset CreatedAt);

public enum ApprovalResult
{
    Approved,

    // Approved or turned down already, or the account that sent it is gone.
    Gone,

    // Whoever sent it runs a shop by now. Someone runs one shop at most, so the request stays.
    RunsAShop,
}

// What became of approving a request. Request is null when it was gone, and ShopId is only
// filled when it was approved.
public sealed record Approval(ApprovalResult Result, OpenShopRequest? Request = null, int ShopId = 0);

// Barbershops that ask to join the platform. Their owner sends the request, and the platform
// admin approves it or turns it down.
public sealed class ShopRequestService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    ShopAccess shops,
    TimeProvider clock)
{
    // The request of this account that waits for an answer, or null.
    public Task<ShopRequest?> FindOfAsync(string accountId, CancellationToken cancellationToken = default) =>
        db.ShopRequests.AsNoTracking()
            .SingleOrDefaultAsync(request => request.AccountId == accountId, cancellationToken);

    // Sends the request of an account, or changes it when it sent one already. True when it is
    // new. The caller checked the details.
    public async Task<bool> SendAsync(
        string accountId, ShopDetails shop, string language, CancellationToken cancellationToken = default)
    {
        var request = await db.ShopRequests.SingleOrDefaultAsync(r => r.AccountId == accountId, cancellationToken);
        var isNew = request is null;
        if (request is null)
        {
            request = new ShopRequest
            {
                AccountId = accountId,
                Name = shop.Name,
                Address = shop.Address,
                Phone = shop.Phone,
                Language = language,
                CreatedAt = clock.GetUtcNow(),
            };
            db.ShopRequests.Add(request);
        }
        else
        {
            request.Name = shop.Name;
            request.Address = shop.Address;
            request.Phone = shop.Phone;
            request.Language = language;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        // SQL Server wraps errors that may pass, such as a deadlock, in a second exception.
        catch (Exception exception) when (isNew
            && (exception is DbUpdateException || exception.InnerException is DbUpdateException))
        {
            // A second tap may have sent it at the same moment: the database keeps one per account.
            db.ChangeTracker.Clear();
            if (!await db.ShopRequests.AnyAsync(r => r.AccountId == accountId, cancellationToken))
            {
                throw;
            }

            return false;
        }

        return isNew;
    }

    // All requests that wait for an answer, the oldest first.
    public async Task<IReadOnlyList<OpenShopRequest>> ListAsync(CancellationToken cancellationToken = default) =>
        await Open(db.ShopRequests).ToListAsync(cancellationToken);

    // Makes a shop of a request, run by whoever sent it, and deletes the request.
    public async Task<Approval> ApproveAsync(int requestId) =>
        // All of it or nothing. Written this way because the database may ask to try again (see
        // ServiceRegistration).
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync();

            // Deleting it first holds it until the end, so that approving it twice at the same
            // moment makes one shop. Leaving before the end puts it back.
            if (await Open(db.ShopRequests.Where(r => r.Id == requestId)).SingleOrDefaultAsync() is not { } request
                || await db.ShopRequests.Where(r => r.Id == requestId).ExecuteDeleteAsync() == 0)
            {
                return new Approval(ApprovalResult.Gone);
            }

            if (await shops.RunsAShopAsync(request.ApplicantEmail))
            {
                return new Approval(ApprovalResult.RunsAShop, request);
            }

            var shop = new Shop
            {
                Name = request.ShopName,
                Address = request.Address,
                Phone = request.Phone,
                CreatedAt = clock.GetUtcNow(),
            };
            db.Shops.Add(shop);
            await db.SaveChangesAsync();
            db.ShopAdmins.Add(
                new ShopAdmin { ShopId = shop.Id, NormalizedEmail = users.NormalizeEmail(request.ApplicantEmail) });
            await db.SaveChangesAsync();

            await transaction.CommitAsync();
            return new Approval(ApprovalResult.Approved, request, shop.Id);
        });

    // Turns a request down and deletes it. Null when it is gone already.
    public async Task<OpenShopRequest?> TurnDownAsync(int requestId)
    {
        if (await Open(db.ShopRequests.Where(r => r.Id == requestId)).SingleOrDefaultAsync() is not { } request)
        {
            return null;
        }

        return await db.ShopRequests.Where(r => r.Id == requestId).ExecuteDeleteAsync() > 0 ? request : null;
    }

    private IQueryable<OpenShopRequest> Open(IQueryable<ShopRequest> requests) =>
        from request in requests
        join user in db.Users on request.AccountId equals user.Id
        orderby request.CreatedAt, request.Id
        select new OpenShopRequest(
            request.Id,
            request.Name,
            request.Address,
            request.Phone,
            user.Name,
            user.Email!,
            request.Language,
            request.CreatedAt);
}
