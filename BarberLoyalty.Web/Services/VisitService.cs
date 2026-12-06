using System.Security.Cryptography;
using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public enum VisitStatus
{
    Accepted,
    UnknownCode,
    Expired,
    AlreadyUsed,
    AlreadyVisitedToday,
    TooManyAttempts,
}

// Points (after the visit) and IsFreeVisit only mean something when the status is Accepted.
public sealed record VisitResult(VisitStatus Status, int Points = 0, bool IsFreeVisit = false);

// A code on the admin screen: how long it still works, and the visit that was made with it.
public sealed record CodeState(VisitToken Token, TimeSpan TimeLeft, RecordedVisit? Visit);

// The visit flow: the admin creates a code, and a customer redeems it.
public sealed class VisitService(
    ApplicationDbContext db,
    CardService cards,
    BackupCodeAttemptLimiter limiter,
    TimeProvider clock,
    IVisitNotifier notifier,
    ILogger<VisitService> logger)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);

    // No characters that look alike (0/O, 1/I). Capitals only, because the database ignores case.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int QrCodeLength = 26; // 130 random bits
    private const int BackupCodeLength = 6;

    public async Task<VisitToken> CreateTokenAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var token = new VisitToken
        {
            Code = RandomNumberGenerator.GetString(Alphabet, QrCodeLength),
            BackupCode = RandomNumberGenerator.GetString(Alphabet, BackupCodeLength),
            CreatedAt = now,
            ExpiresAt = now + CodeLifetime,
        };

        db.VisitTokens.Add(token);
        await db.SaveChangesAsync(cancellationToken);
        return token;
    }

    // For the admin screen. Null when there is no code with this id.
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

    // A scanned QR code.
    public async Task<VisitResult> RedeemQrCodeAsync(
        string customerId, string code, CancellationToken cancellationToken = default)
    {
        var token = await db.VisitTokens.SingleOrDefaultAsync(t => t.Code == code, cancellationToken);
        return await RedeemAsync(customerId, token, cancellationToken);
    }

    // A typed backup code.
    public async Task<VisitResult> RedeemBackupCodeAsync(
        string customerId, string backupCode, CancellationToken cancellationToken = default)
    {
        if (!limiter.TryUseAttempt(customerId))
        {
            return new VisitResult(VisitStatus.TooManyAttempts);
        }

        var typed = backupCode.Replace(" ", "").Replace("-", "").ToUpperInvariant();

        // An old code can come back by chance; the newest one is on the admin screen.
        var token = await db.VisitTokens
            .Where(t => t.BackupCode == typed)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        return await RedeemAsync(customerId, token, cancellationToken);
    }

    private async Task<VisitResult> RedeemAsync(
        string customerId, VisitToken? token, CancellationToken cancellationToken)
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

        var day = ShopCalendar.DayOf(now);
        if (await HasVisitedOnAsync(customerId, day, cancellationToken))
        {
            return new VisitResult(VisitStatus.AlreadyVisitedToday);
        }

        var pointsBefore = await cards.GetPointsAsync(customerId, cancellationToken);

        token.UsedAt = now;
        var visit = new Visit { CustomerId = customerId, VisitedAt = now, Day = day, VisitTokenId = token.Id };
        db.Visits.Add(visit);

        try
        {
            // One transaction: the code is marked as used and the visit is stored, or neither.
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

            throw;
        }

        var result = new VisitResult(
            VisitStatus.Accepted,
            LoyaltyCard.AfterVisit(pointsBefore),
            LoyaltyCard.IsFreeVisit(pointsBefore));
        await TellAdminAsync(visit, result);
        return result;
    }

    // The visit is stored. A failure here must not turn the scan into an error: the admin
    // screen also asks for the result itself.
    private async Task TellAdminAsync(Visit visit, VisitResult result)
    {
        try
        {
            var name = await NameOfAsync(visit.CustomerId, CancellationToken.None);
            await notifier.VisitRecordedAsync(
                new RecordedVisit(visit.VisitTokenId, name, result.Points, result.IsFreeVisit));
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception, "The admin screen was not told about the visit with code {TokenId}.", visit.VisitTokenId);
        }
    }

    // A visit with the result it had when it was made, whatever changed on the card since.
    private async Task<RecordedVisit> DescribeAsync(Visit visit, CancellationToken cancellationToken)
    {
        var pointsBefore = await cards.GetPointsBeforeAsync(visit.CustomerId, visit.VisitedAt, cancellationToken);

        return new RecordedVisit(
            visit.VisitTokenId,
            await NameOfAsync(visit.CustomerId, cancellationToken),
            LoyaltyCard.AfterVisit(pointsBefore),
            LoyaltyCard.IsFreeVisit(pointsBefore));
    }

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
