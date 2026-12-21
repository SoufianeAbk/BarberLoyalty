namespace BarberLoyalty.Web.Models;

// The bar with the steps of something that takes more than one page. Current is the number of the
// step on screen, the first one being 1.
public sealed record StepsViewModel(int Current, IReadOnlyList<Step> Steps);

// Url goes back to a step that is done. Null when there is no way back to it.
public sealed record Step(string Text, string? Url = null);
