using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The base of every admin page: for the admin only, and never cached.
[Area("Admin")]
[Authorize(Roles = AdminAccount.Role)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public abstract class AdminController : Controller;
