namespace BarberLoyalty.Site;

// One page of the website, with its address in each language. An empty slug is the home page.
public sealed record SitePage(string Controller, string Action, string Dutch, string French, string English)
{
    public string Slug(string language) => language switch
    {
        "nl" => Dutch,
        "fr" => French,
        _ => English,
    };
}

public static class SitePages
{
    public static readonly SitePage Home = new("Pages", "Home", "", "", "");
    public static readonly SitePage Features = new("Pages", "Features", "functies", "fonctionnalites", "features");
    public static readonly SitePage About = new("Pages", "About", "over-ons", "a-propos", "about-us");
    public static readonly SitePage Contact = new("Contact", "Contact", "contact", "contact", "contact");
    public static readonly SitePage Privacy = new("Pages", "Privacy", "privacy", "confidentialite", "privacy");

    public static readonly IReadOnlyList<SitePage> All = [Home, Features, About, Contact, Privacy];

    public static string Path(SitePage page, string language) =>
        page.Slug(language) is { Length: > 0 } slug ? $"/{language}/{slug}" : $"/{language}";

    // In the language of the page on screen.
    public static string Path(SitePage page) => Path(page, SiteLanguages.Current);
}
