using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// For pages about the signed-in customer's card at the shop in the address ({shopId}). It makes
// that shop the current one, so that everything the page reads is about it, and gives the views
// ViewData["ShopId"], ViewData["ShopName"] and ViewData["ShopDisabled"] (the platform has
// switched the shop off). It answers 404 when the account has no card there. Goes together with
// [Authorize].
public sealed class CustomerCardAttribute() : TypeFilterAttribute(typeof(CustomerCardFilter));

internal sealed class CustomerCardFilter(
    ShopAccess shops,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IStringLocalizer<SharedResource> texts) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (await users.GetUserAsync(context.HttpContext.User) is not { } customer)
        {
            // Signed in with an account that is gone, for example deleted on another phone.
            await signInManager.SignOutAsync();
            context.Result = new RedirectToActionResult("Index", "Home", null);
            return;
        }

        if (!int.TryParse(context.RouteData.Values["shopId"] as string, out var shopId)
            || await shops.UseCardAsync(customer.Id, shopId, context.HttpContext.RequestAborted) is not { } shop)
        {
            context.Result = new NotFoundResult();
            return;
        }

        var controller = (Controller)context.Controller;
        controller.ViewData["ShopId"] = shop.Id;
        controller.ViewData["ShopName"] = ShopNames.Shown(shop.Name, texts);
        controller.ViewData["ShopDisabled"] = shop.IsDisabled;
        await next();
    }
}
