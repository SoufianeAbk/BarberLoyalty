using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Admin.Models;

// ShowTestTools is only true on a developer's computer.
public sealed record CustomerListViewModel(
    string? Search, IReadOnlyList<CustomerSummary> Customers, bool ShowTestTools);
