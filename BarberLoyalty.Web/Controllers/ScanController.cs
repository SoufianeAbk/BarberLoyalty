using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// What the scanner shows after sending in a code. Points, MaxPoints and IsFreeVisit only mean
// something when the status is Accepted. Message is the text to show, in the language of the page.
public sealed record ScanResponse(string Status, string Message, int Points, int MaxPoints, bool IsFreeVisit);

// The scanner of a customer: they scan the QR code on the counter screen of a shop, or type its
// backup code. The server decides what the code is worth and which shop it is for; the customer
// is the signed-in account and nothing the app sends. Everything here is personal and never
// cached.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ScanController(
    VisitService visits,
    ShopAccess shops,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IStringLocalizer<SharedResource> L) : Controller
{
    // A code never gets near this long, so anything longer is not one.
    private const int MaxCodeLength = 64;

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Index() =>
        await shops.UseShopOfAdminAsync(User) is not null
            ? RedirectToAction("Index", "Visits", new { area = "Admin" })
            : View();

    // The text of a scanned QR code.
    [HttpPost]
    public Task<IActionResult> Redeem(string? code) =>
        RedeemAsync(code, (customerId, text) => visits.RedeemQrCodeAsync(customerId, text));

    // The code a customer typed because the camera did not work. Attempts are limited.
    [HttpPost]
    public Task<IActionResult> RedeemBackup(string? code) =>
        RedeemAsync(code, (customerId, text) => visits.RedeemBackupCodeAsync(customerId, text));

    // The scanner asks for a plain answer, so this does not use [Authorize], which would send
    // it to the sign-in page. No cancellation either: when the phone disconnects right after
    // the scan, the visit is still recorded or refused as a whole.
    private async Task<IActionResult> RedeemAsync(string? code, Func<string, string, Task<VisitResult>> redeem)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }

        // Whoever runs a shop is not a customer.
        if (await shops.UseShopOfAdminAsync(User) is not null)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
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
        var text = result.Status switch
        {
            VisitStatus.Accepted => L["VisitRecordedTitle"],
            VisitStatus.UnknownCode => L["ScanUnknownCode"],
            VisitStatus.Expired => L["ScanExpired"],
            VisitStatus.AlreadyUsed => L["ScanAlreadyUsed"],
            VisitStatus.AlreadyVisitedToday => L["ScanAlreadyVisitedToday"],
            VisitStatus.TooManyAttempts => L["ScanTooManyAttempts"],
            _ => throw new ArgumentOutOfRangeException(nameof(result), result.Status, "Unknown status."),
        };

        return new ScanResponse(
            result.Status.ToString(), text.Value, result.Points, result.PointsNeeded, result.IsFreeVisit);
    }
}
