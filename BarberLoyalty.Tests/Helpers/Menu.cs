using System.Text.RegularExpressions;

namespace BarberLoyalty.Tests;

// The menu at the top of a page.
internal static class Menu
{
    // Its links in their order: where they go and what they say. The icons are left out.
    public static List<(string Href, string Text)> Of(string page) =>
        Regex.Matches(page, "<a class=\"nav-link\"[^>]*href=\"([^\"]+)\"[^>]*>(.*?)</a>", RegexOptions.Singleline)
            .Select(link => (
                link.Groups[1].Value,
                Regex.Replace(link.Groups[2].Value, "<svg.*?</svg>", "", RegexOptions.Singleline).Trim()))
            .ToList();
}
