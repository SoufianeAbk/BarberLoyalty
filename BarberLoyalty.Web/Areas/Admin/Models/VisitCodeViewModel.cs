using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Admin.Models;

// The screen of one code. Reward is what the shop gives for a full card, null for the usual one.
public sealed record VisitCodeViewModel(
    int TokenId,
    string QrSvg,
    string BackupCode,
    int SecondsLeft,
    RecordedVisit? Visit,
    string? Reward);
