using BarberLoyalty.Web.Areas.Admin.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The counter screen: a new code for each visit, and its result as soon as it is scanned.
public sealed class VisitsController(
    VisitService visits, CustomerService customers, IWebHostEnvironment environment) : AdminController
{
    [HttpGet]
    public IActionResult Index() => View();

    // "New visit": a code that works once, for 60 seconds.
    [HttpPost]
    public async Task<IActionResult> New(CancellationToken cancellationToken)
    {
        var token = await visits.CreateTokenAsync(cancellationToken);
        return RedirectToAction(nameof(Show), new { id = token.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Show(int id, CancellationToken cancellationToken)
    {
        if (await visits.GetCodeStateAsync(id, cancellationToken) is not { } state)
        {
            return NotFound();
        }

        return View(new VisitCodeViewModel(
            id,
            QrCodeSvg.Render(state.Token.Code),
            // In two halves, which are easier to read aloud and to type.
            state.Token.BackupCode.Insert(3, " "),
            SecondsLeft(state),
            state.Visit,
            // The test tools need to know who can "scan".
            environment.IsDevelopment()
                ? await customers.ListAsync(cancellationToken: cancellationToken)
                : null));
    }

    // The screen asks this when it may have missed the live message.
    [HttpGet]
    public async Task<IActionResult> Status(int id, CancellationToken cancellationToken) =>
        await visits.GetCodeStateAsync(id, cancellationToken) is { } state
            ? Json(new { secondsLeft = SecondsLeft(state), visit = state.Visit })
            : NotFound();

    // Whole seconds, rounded up. A used code has none left.
    private static int SecondsLeft(CodeState state) =>
        state.Token.UsedAt is null ? (int)Math.Ceiling(state.TimeLeft.TotalSeconds) : 0;
}
