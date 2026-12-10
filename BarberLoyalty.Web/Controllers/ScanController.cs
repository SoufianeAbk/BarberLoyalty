using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// What the scanner shows after sending in a code. Message is the text to show, in the language
// of the page. Points, MaxPoints, IsFreeVisit, CardUrl (the card of that shop) and FreeText (what
// that shop gives, when this was the free visit) only mean something when the status is Accepted,
// and Detail when it is JoinNeeded.
public sealed record ScanResponse(
    string Status,
    string Message,
    int Points,
    int MaxPoints,
    bool IsFreeVisit,
    string? Detail = null,
    string? CardUrl = null,
    string? FreeText = null);

// The scanner of a customer: they scan the QR code on the counter screen of a shop, or type its
// backup code. The server decides what the code is worth and which shop it is for; the customer
// is the signed-in account and nothing the app sends. A barber can use it too, at someone else's
// shop. Everything here is personal and never cached.
[CustomerSide]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ScanController(
    VisitService visits,
    ICurrentShop currentShop,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IStringLocalizer<SharedResource> L) : Controller
{
    // A code never gets near this long, so anything longer is not one.
    private const int MaxCodeLength = 64;

    [Authorize]
    [HttpGet]
    public IActionResult Index() => View();

    // The text of a scanned QR code. join is sent once the customer agreed to join its shop.
    [HttpPost]
    public Task<IActionResult> Redeem(string? code, bool join) =>
        RedeemAsync(code, (customerId, text) => visits.RedeemQrCodeAsync(customerId, text, join));

    // The code a customer typed because the camera did not work. Attempts are limited.
    [HttpPost]
    public Task<IActionResult> RedeemBackup(string? code, bool join) =>
        RedeemAsync(code, (customerId, text) => visits.RedeemBackupCodeAsync(customerId, text, join));

    // The scanner asks for a plain answer, so this does not use [Authorize], which would send
    // it to the sign-in page. No cancellation either: when the phone disconnects right after
    // the scan, the visit is still recorded or refused as a whole.
    private async Task<IActionResult> RedeemAsync(string? code, Func<string, string, Task<VisitResult>> redeem)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }

        if (await users.GetUserAsync(User) is not { } customer)
        {
            // Signed in with an account that is gone, for example deleted on another phone.
            await signInManager.SignOutAsync();
            return Unauthorized();
        }

        code = code?.Trim() ?? "";
        var result = code.Length is 0 or > MaxCodeLength
            ? new VisitResult(VisitStatus.UnknownCode)
            : await redeem(customer.Id, code);

        var response = Describe(result);
        return result.Status == VisitStatus.TooManyAttempts
            ? StatusCode(StatusCodes.Status429TooManyRequests, response)
            : Json(response);
    }

    private ScanResponse Describe(VisitResult result)
    {
        var shop = result.ShopName is { } name ? ShopNames.Shown(name, L) : "";
        var text = result.Status switch
        {
            VisitStatus.Accepted => L["VisitRecordedTitle"],
            VisitStatus.JoinNeeded => L["ScanJoinTitle", shop],
            VisitStatus.OwnShop => L["ScanOwnShop"],
            VisitStatus.ShopDisabled => L["ScanShopDisabled"],
            VisitStatus.UnknownCode => L["ScanUnknownCode"],
            VisitStatus.Expired => L["ScanExpired"],
            VisitStatus.AlreadyUsed => L["ScanAlreadyUsed"],
            VisitStatus.AlreadyVisitedToday => L["ScanAlreadyVisitedToday"],
            VisitStatus.TooManyAttempts => L["ScanTooManyAttempts"],
            _ => throw new ArgumentOutOfRangeException(nameof(result), result.Status, "Unknown status."),
        };

        return new ScanResponse(
            result.Status.ToString(),
            text.Value,
            result.Points,
            result.PointsNeeded,
            result.IsFreeVisit,
            result.Status == VisitStatus.JoinNeeded ? L["ScanJoinText", shop].Value : null,
            // The visit made the shop of the code the current one.
            result.Status == VisitStatus.Accepted
                ? Url.Action("Index", "Card", new { shopId = currentShop.ShopId })
                : null,
            result.IsFreeVisit ? Rewards.FreeVisit(result.Reward, L) : null);
    }
}
