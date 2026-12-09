using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The base of every admin page: only for whoever runs a shop, about that shop only, and never
// cached.
[Area("Admin")]
[Authorize(Policy = Policies.ShopAdmin)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public abstract class AdminController : Controller;
