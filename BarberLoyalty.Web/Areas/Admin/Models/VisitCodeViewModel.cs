using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Admin.Models;

// The screen of one code.
public sealed record VisitCodeViewModel(
    int TokenId,
    string QrSvg,
    string BackupCode,
    int SecondsLeft,
    RecordedVisit? Visit,
    int PointsNeeded);
