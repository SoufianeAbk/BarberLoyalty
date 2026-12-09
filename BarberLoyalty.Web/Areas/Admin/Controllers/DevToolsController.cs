using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// Test tools for a developer's computer: made-up customers to try the counter screen with, and a
// second shop to check that shops do not see each other. Everywhere else these actions do not
// exist.
[DevelopmentOnly]
public sealed class DevToolsController(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IStringLocalizer<SharedResource> L) : AdminController
{
    public const string SecondBarber = "barber2@example.test";

    // Made-up people, with an empty, a started and a full card.
    private static readonly (string Name, string Email, int Points)[] TestCustomers =
    [
        ("Test Anna", "anna@example.test", 0),
        ("Test Bram", "bram@example.test", 3),
        ("Test Chloë", "chloe@example.test", 7),
    ];

    // The second shop's. Anna comes there too, with a card of her own.
    private static readonly (string Name, string Email, int Points)[] SecondShopCustomers =
    [
        ("Test Anna", "anna@example.test", 5),
        ("Test Dirk", "dirk@example.test", 2),
        ("Test Els", "els@example.test", 6),
    ];

    // Made-up customers of this shop.
    [HttpPost]
    public async Task<IActionResult> AddTestCustomers(string? returnUrl, CancellationToken cancellationToken)
    {
        await AddCustomersAsync(HttpContext.RequestServices, TestCustomers, cancellationToken);
        return Back(returnUrl);
    }

    // A second shop with its own barber, customers, opening hours and an appointment. Making
    // shops is for the platform admin.
    [HttpPost]
    [Authorize(Policy = Policies.PlatformAdmin)]
    public async Task<IActionResult> AddSecondShop(string? returnUrl, CancellationToken cancellationToken)
    {
        var barber = users.NormalizeEmail(SecondBarber);
        if (!await db.ShopAdmins.AnyAsync(admin => admin.NormalizedEmail == barber, cancellationToken))
        {
            var shop = new Shop { Name = "Second test shop", CreatedAt = clock.GetUtcNow() };
            db.Shops.Add(shop);
            await db.SaveChangesAsync(cancellationToken);
            db.ShopAdmins.Add(new ShopAdmin { ShopId = shop.Id, NormalizedEmail = barber });
            await db.SaveChangesAsync(cancellationToken);

            // This request is about the shop of whoever pressed the button, so the rest is done
            // with services of its own, for the new shop.
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ICurrentShop>().Use(shop.Id);
            await FillAsync(scope.ServiceProvider, cancellationToken);
        }

        TempData["Message"] = L["DevShopAdded", SecondBarber].Value;
        return Back(returnUrl);
    }

    // Customers, opening hours every day, and one appointment for tomorrow.
    private async Task FillAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var customers = await AddCustomersAsync(services, SecondShopCustomers, cancellationToken);

        var bookings = services.GetRequiredService<BookingService>();
        var week = Enum.GetValues<DayOfWeek>()
            .Select(day => new OpeningHours { Day = day, Opens = new TimeOnly(10, 0), Closes = new TimeOnly(21, 0) })
            .ToList();
        await bookings.SaveScheduleAsync(Agenda.DefaultLength, week, cancellationToken);
        await bookings.BookAsync(
            customers[^1].Id,
            ShopCalendar.DayOf(clock.GetUtcNow()).AddDays(1),
            new TimeOnly(11, 0),
            Languages.Default,
            cancellationToken: cancellationToken);
    }

    // Makes the accounts that are not there yet, and gives them a card at the current shop of
    // these services. Someone who has one there already is left as they are.
    private async Task<IReadOnlyList<ApplicationUser>> AddCustomersAsync(
        IServiceProvider services,
        IEnumerable<(string Name, string Email, int Points)> people,
        CancellationToken cancellationToken)
    {
        var accounts = services.GetRequiredService<UserManager<ApplicationUser>>();
        var database = services.GetRequiredService<ApplicationDbContext>();
        var shopId = services.GetRequiredService<ICurrentShop>().Require();
        var cards = services.GetRequiredService<CardService>();

        var customers = new List<ApplicationUser>();
        foreach (var (name, email, points) in people)
        {
            var customer = await accounts.FindByEmailAsync(email);
            if (customer is null)
            {
                customer = new ApplicationUser { Name = name, UserName = email, Email = email, EmailConfirmed = true };
                var result = await accounts.CreateAsync(customer);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException(
                        "The test customer could not be made: " + string.Join(" ", result.Errors.Select(e => e.Description)));
                }
            }

            customers.Add(customer);
            if (await database.ShopCustomers.AnyAsync(member => member.CustomerId == customer.Id, cancellationToken))
            {
                continue;
            }

            database.ShopCustomers.Add(
                new ShopCustomer { ShopId = shopId, CustomerId = customer.Id, JoinedAt = clock.GetUtcNow() });
            await database.SaveChangesAsync(cancellationToken);

            if (points > 0)
            {
                await cards.SetFromPaperCardAsync(customer.Id, points, cancellationToken);
            }
        }

        return customers;
    }

    private IActionResult Back(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Visits");
}
