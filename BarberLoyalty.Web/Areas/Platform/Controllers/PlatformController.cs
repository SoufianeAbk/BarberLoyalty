using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Areas.Platform.Controllers;

// The base of every page of the platform admin: only for them, and never cached.
[Area("Platform")]
[Authorize(Policy = Policies.PlatformAdmin)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public abstract class PlatformController : Controller;
