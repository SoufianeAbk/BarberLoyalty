using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Admin.Models;

// The screen of one code. TestCustomers is only filled on a developer's computer.
public sealed record VisitCodeViewModel(
    int TokenId,
    string QrSvg,
    string BackupCode,
    int SecondsLeft,
    RecordedVisit? Visit,
    IReadOnlyList<CustomerSummary>? TestCustomers);
