using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Admin.Models;

// ShowTestTools is only true on a developer's computer, and CanAddShop only there for the
// platform admin.
public sealed record CustomerListViewModel(
    string? Search,
    IReadOnlyList<CustomerSummary> Customers,
    int PointsNeeded,
    bool ShowTestTools,
    bool CanAddShop);
