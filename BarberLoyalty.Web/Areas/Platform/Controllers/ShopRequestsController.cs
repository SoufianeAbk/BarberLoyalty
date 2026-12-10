using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Areas.Platform.Controllers;

// Answering a barbershop that asked to join: approving it, which makes it a shop, or turning it
// down. The requests are listed on the page with the shops.
public sealed class ShopRequestsController(
    ShopRequestService requests,
    IShopRequestMailer mailer,
    IOptions<PlatformOptions> platform,
    IStringLocalizer<SharedResource> L) : PlatformController
{
    [HttpPost]
    public async Task<IActionResult> Approve(int id)
    {
        var approval = await requests.ApproveAsync(id);
        if (approval.Request is not { } request)
        {
            TempData["Warning"] = L["ShopRequestGone"].Value;
        }
        else if (approval.Result == ApprovalResult.RunsAShop)
        {
            TempData["Warning"] = L["ShopRequestRunsShop", request.ApplicantEmail].Value;
        }
        else
        {
            var appAddress = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
            if (await mailer.ApprovedAsync(request.ApplicantEmail, request.ShopName, appAddress, request.Language))
            {
                TempData["Message"] = L["ShopApproved", request.ShopName, request.ApplicantEmail].Value;
            }
            else
            {
                TempData["Warning"] = L["ShopApprovedNoMail", request.ShopName, request.ApplicantEmail].Value;
            }

            return RedirectToAction("Details", "Shops", new { id = approval.ShopId });
        }

        return RedirectToAction("Index", "Shops");
    }

    // The page asks once more before it sends this.
    [HttpPost]
    public async Task<IActionResult> TurnDown(int id)
    {
        var contact = string.IsNullOrWhiteSpace(platform.Value.ContactEmail)
            ? null
            : platform.Value.ContactEmail.Trim();

        if (await requests.TurnDownAsync(id) is not { } request)
        {
            TempData["Warning"] = L["ShopRequestGone"].Value;
        }
        else if (await mailer.TurnedDownAsync(request.ApplicantEmail, request.ShopName, contact, request.Language))
        {
            TempData["Message"] = L["ShopTurnedDown", request.ShopName, request.ApplicantEmail].Value;
        }
        else
        {
            TempData["Warning"] = L["ShopTurnedDownNoMail", request.ShopName, request.ApplicantEmail].Value;
        }

        return RedirectToAction("Index", "Shops");
    }
}
