using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BarberLoyalty.Web.Models;

// The form a barbershop fills in to join the platform.
public class ShopRequestViewModel
{
    public string? Name { get; set; }

    public string? Address { get; set; }

    public string? Phone { get; set; }

    // The two below are only for what the page says: they never come from the request.

    // The address of the account that asks, which is where the answer goes.
    [BindNever]
    public string Email { get; set; } = "";

    // Whether a request was sent already and waits for approval.
    [BindNever]
    public bool Waiting { get; set; }
}
