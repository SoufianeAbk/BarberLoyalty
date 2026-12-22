namespace BarberLoyalty.Site;

// What the website says about where to go. Everything is optional: what is empty is not shown.
public sealed class SiteOptions
{
    // Where the website itself is, such as https://www.example.com. Search engines and social media
    // need whole addresses. Without it, the address of the request is used.
    public string Url { get; set; } = "";

    // Where the app Loyalty Card runs. Without it there are no buttons that lead to the app.
    public string AppUrl { get; set; } = "";

    // An address that everyone may see, next to the contact form.
    public string ContactEmail { get; set; } = "";

    public string InstagramUrl { get; set; } = "";
    public string FacebookUrl { get; set; } = "";
    public string TikTokUrl { get; set; } = "";

    public string? App => WholeAddress(AppUrl);

    // The app asks to sign in or to create an account first, and then for the details of the shop.
    public string? RegisterShop => App is { } app ? $"{app}/Account/Register?returnUrl=%2FShopRequest" : null;

    public string? Email => string.IsNullOrWhiteSpace(ContactEmail) ? null : ContactEmail.Trim();

    public IEnumerable<(string Name, string Address)> Social()
    {
        foreach (var (name, address) in new[] { ("Instagram", InstagramUrl), ("Facebook", FacebookUrl), ("TikTok", TikTokUrl) })
        {
            if (WholeAddress(address) is { } whole)
            {
                yield return (name, whole);
            }
        }
    }

    public string Address(HttpRequest request) => WholeAddress(Url) ?? $"{request.Scheme}://{request.Host}";

    // Only a web address, never something else that a link could start.
    private static string? WholeAddress(string address) =>
        Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"
            ? uri!.ToString().TrimEnd('/')
            : null;
}
