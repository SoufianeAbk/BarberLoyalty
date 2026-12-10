using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public enum VisitStatus
{
    Accepted,

    // The code is good, but its shop is new to this customer: they are asked first.
    JoinNeeded,

    // A code of a shop that the person runs. They are not its customer.
    OwnShop,

    // The platform has switched the shop of the code off.
    ShopDisabled,
    UnknownCode,
    Expired,
    AlreadyUsed,
    AlreadyVisitedToday,
    TooManyAttempts,
}

// Points (after the visit), IsFreeVisit, PointsNeeded (what fills a card at that shop) and
// Reward (what its free visit gives, null for the usual one) only mean something when the status
// is Accepted, and ShopName when it is JoinNeeded.
public sealed record VisitResult(
    VisitStatus Status,
    int Points = 0,
    bool IsFreeVisit = false,
    int PointsNeeded = Shop.DefaultPointsNeeded,
    string? ShopName = null,
    string? Reward = null);

// A code on the admin screen: how long it still works, and the visit that was made with it.
public sealed record CodeState(VisitToken Token, TimeSpan TimeLeft, RecordedVisit? Visit);

// The visit flow: the barber of a shop creates a code, and a customer redeems it.
public sealed class VisitService(
    ApplicationDbContext db,
    ICurrentShop currentShop,
    CardService cards,
    BackupCodeAttemptLimiter limiter,
    IBackupCodeGenerator backupCodes,
    TimeProvider clock,
    IVisitNotifier notifier,
    ILogger<VisitService> logger)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);

    // A new code for the counter screen of the current shop.
    public async Task<VisitToken> CreateTokenAsync(CancellationToken cancellationToken = default)
    {
        var shopId = currentShop.Require();
        var now = clock.GetUtcNow();
        var token = new VisitToken
        {
            ShopId = shopId,
            Code = VisitCodes.New(VisitCodes.QrLength),
            BackupCode = await FreeBackupCodeAsync(now, cancellationToken),
            CreatedAt = now,
            ExpiresAt = now + CodeLifetime,
        };

        db.VisitTokens.Add(token);
        await db.SaveChangesAsync(cancellationToken);
        return token;
    }

    // A backup code that no code that can still be used has, at any shop: what a customer types
    // must never fit two of them.
    private async Task<string> FreeBackupCodeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The first one is nearly always free. The limit only guards against a broken generator.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = backupCodes.Next();

            // Across shops on purpose: a customer who types a code does not say which shop it is.
            var taken = await db.VisitTokens.IgnoreQueryFilters().AnyAsync(
                t => t.BackupCode == code && t.UsedAt == null && t.ExpiresAt > now, cancellationToken);
            if (!taken)
            {
                return code;
            }
        }

        throw new InvalidOperationException("No free backup code was found.");
    }

    // For the admin screen. Null when the current shop has no code with this id.
    public async Task<CodeState?> GetCodeStateAsync(int tokenId, CancellationToken cancellationToken = default)
    {
        var token = await db.VisitTokens.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == tokenId, cancellationToken);
        if (token is null)
        {
            return null;
        }

        var timeLeft = token.ExpiresAt - clock.GetUtcNow();
        var visit = await db.Visits.AsNoTracking()
            .SingleOrDefaultAsync(v => v.VisitTokenId == tokenId, cancellationToken);

        return new CodeState(
            token,
            timeLeft > TimeSpan.Zero ? timeLeft : TimeSpan.Zero,
            visit is null ? null : await DescribeAsync(visit, cancellationToken));
    }

    // A scanned QR code. join says that the customer agreed to join the shop, if it is new to
    // them: without it the answer is JoinNeeded and nothing is stored.
    public async Task<VisitResult> RedeemQrCodeAsync(
        string customerId, string code, bool join = false, CancellationToken cancellationToken = default)
    {
        // Across shops on purpose: the code is what says which shop this is.
        var token = await db.VisitTokens.IgnoreQueryFilters()
            .SingleOrDefaultAsync(t => t.Code == code, cancellationToken);
        return await RedeemAsync(customerId, token, join, cancellationToken);
    }

    // A typed backup code.
    public async Task<VisitResult> RedeemBackupCodeAsync(
        string customerId, string backupCode, bool join = false, CancellationToken cancellationToken = default)
    {
        if (!limiter.TryUseAttempt(customerId))
        {
            return new VisitResult(VisitStatus.TooManyAttempts);
        }

        var typed = backupCode.Replace(" ", "").Replace("-", "").ToUpperInvariant();

        // Across shops on purpose: the code is what says which shop this is. An old code can come
        // back by chance, but only the newest one with it can still be used (see
        // FreeBackupCodeAsync).
        var token = await db.VisitTokens.IgnoreQueryFilters()
            .Where(t => t.BackupCode == typed)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return await RedeemAsync(customerId, token, join, cancellationToken);
    }

    private async Task<VisitResult> RedeemAsync(
        string customerId, VisitToken? token, bool join, CancellationToken cancellationToken, int attempt = 1)
    {
        var now = clock.GetUtcNow();

        if (token is null)
        {
            return new VisitResult(VisitStatus.UnknownCode);
        }

        if (token.UsedAt is not null)
        {
            return new VisitResult(VisitStatus.AlreadyUsed);
        }

        if (now >= token.ExpiresAt)
        {
            return new VisitResult(VisitStatus.Expired);
        }

        // From here on everything is about the shop that showed the code.
        currentShop.Use(token.ShopId);

        if (await db.ShopsRunBy(customerId).ContainsAsync(token.ShopId, cancellationToken))
        {
            return new VisitResult(VisitStatus.OwnShop);
        }

        // The membership is read before the points on the card: when a visit or change lands after
        // this, saving fails.
        var member = await db.ShopCustomers.SingleOrDefaultAsync(
            row => row.CustomerId == customerId, cancellationToken);
        var shop = await db.Shops.AsNoTracking().SingleAsync(row => row.Id == token.ShopId, cancellationToken);

        // A code made just before the shop was switched off is worth nothing, and nobody joins it.
        if (shop.IsDisabled)
        {
            return new VisitResult(VisitStatus.ShopDisabled);
        }

        // The first visit to a shop joins it, once the customer has agreed: the shop then sees
        // their name and email address. Until then the code stays unused.
        if (member is null && !join)
        {
            return new VisitResult(VisitStatus.JoinNeeded, ShopName: shop.Name);
        }

        var day = ShopCalendar.DayOf(now);
        if (await HasVisitedOnAsync(customerId, day, cancellationToken))
        {
            return new VisitResult(VisitStatus.AlreadyVisitedToday);
        }

        var card = await cards.GetStateAsync(customerId, cancellationToken);

        if (member is null)
        {
            db.ShopCustomers.Add(
                new ShopCustomer { ShopId = token.ShopId, CustomerId = customerId, JoinedAt = now });
        }
        else
        {
            member.CardVersion++;
        }

        token.UsedAt = now;
        var visit = new Visit
        {
            ShopId = token.ShopId,
            CustomerId = customerId,
            VisitedAt = card.NextEntryAt(now),
            Day = day,
            VisitTokenId = token.Id,
            IsFreeVisit = LoyaltyCard.IsFreeVisit(card.Points, card.PointsNeeded),
            PointsAfter = LoyaltyCard.AfterVisit(card.Points, card.PointsNeeded),
            PointsNeeded = card.PointsNeeded,
        };
        db.Visits.Add(visit);

        try
        {
            // One transaction: the code is marked as used and the visit is stored, with the
            // membership when this is the first one, or none of it.
            await db.SaveChangesAsync(cancellationToken);
        }
        // SQL Server wraps errors that may pass, such as a deadlock, in a second exception.
        catch (Exception exception) when (exception is DbUpdateException || exception.InnerException is DbUpdateException)
        {
            // Another scan was saved after the checks above, and the database refused this one.
            db.ChangeTracker.Clear();

            if (await db.VisitTokens.AnyAsync(t => t.Id == token.Id && t.UsedAt != null, cancellationToken))
            {
                return new VisitResult(VisitStatus.AlreadyUsed);
            }

            if (await HasVisitedOnAsync(customerId, day, cancellationToken))
            {
                return new VisitResult(VisitStatus.AlreadyVisitedToday);
            }

            // The barber changed the card at that very moment. The code was not used, so the
            // visit is worked out again from the card as it is now.
            if (exception is DbUpdateConcurrencyException && attempt < CardService.Attempts)
            {
                var again = await db.VisitTokens.SingleOrDefaultAsync(t => t.Id == token.Id, cancellationToken);
                return await RedeemAsync(customerId, again, join, cancellationToken, attempt + 1);
            }

            throw;
        }

        await TellAdminAsync(visit);
        return new VisitResult(
            VisitStatus.Accepted, visit.PointsAfter, visit.IsFreeVisit, visit.PointsNeeded, Reward: shop.Reward);
    }

    // The visit is stored. A failure here must not turn the scan into an error: the admin
    // screen also asks for the result itself.
    private async Task TellAdminAsync(Visit visit)
    {
        try
        {
            await notifier.VisitRecordedAsync(await DescribeAsync(visit, CancellationToken.None));
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception, "The admin screen was not told about the visit with code {TokenId}.", visit.VisitTokenId);
        }
    }

    // A visit with the result it had when it was made, whatever changed on the card since.
    private async Task<RecordedVisit> DescribeAsync(Visit visit, CancellationToken cancellationToken) =>
        new(
            visit.ShopId,
            visit.VisitTokenId,
            await NameOfAsync(visit.CustomerId, cancellationToken),
            visit.PointsAfter,
            visit.IsFreeVisit,
            visit.PointsNeeded);

    // The name the admin sees. An account without a name shows its email address.
    private async Task<string> NameOfAsync(string customerId, CancellationToken cancellationToken)
    {
        var customer = await db.Users.AsNoTracking()
            .Where(user => user.Id == customerId)
            .Select(user => new { user.Name, user.Email })
            .SingleAsync(cancellationToken);

        return customer.Name.Length > 0 ? customer.Name : customer.Email ?? "";
    }

    private Task<bool> HasVisitedOnAsync(string customerId, DateOnly day, CancellationToken cancellationToken) =>
        db.Visits.AnyAsync(visit => visit.CustomerId == customerId && visit.Day == day, cancellationToken);
}
