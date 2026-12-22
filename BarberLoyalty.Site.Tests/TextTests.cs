using System.Text.RegularExpressions;
using System.Xml.Linq;
using BarberLoyalty.Site;

namespace BarberLoyalty.Site.Tests;

// The texts and the pictures, as they are on disk.
public sealed partial class TextTests
{
    private static readonly Dictionary<string, string> English = Read("");

    [Theory]
    [InlineData(".nl")]
    [InlineData(".fr")]
    public void Every_text_is_there_in_every_language(string language)
    {
        var translated = Read(language);

        Assert.Equal(English.Keys.Order(), translated.Keys.Order());
        Assert.All(translated, text => Assert.False(string.IsNullOrWhiteSpace(text.Value), text.Key));
        // The places for a number or a name are the same.
        Assert.All(translated, text => Assert.Equal(Places(English[text.Key]), Places(text.Value)));
    }

    [Fact]
    public void Every_text_that_is_used_exists_and_every_text_is_used()
    {
        var code = string.Join('\n', Directory
            .EnumerateFiles(RunningSite.Project, "*.*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".cs" or ".cshtml")
            .Where(file => !Regex.IsMatch(file, @"[\\/](obj|bin)[\\/]"))
            .Select(File.ReadAllText));

        var asked = Asked().Matches(code).Select(match => match.Groups[1].Value).ToHashSet();
        Assert.Empty(asked.Except(English.Keys));

        // Some names are put together: NavHome from "Nav" and the page, FaqNeedText from the question.
        var unused = English.Keys.Where(key =>
            !code.Contains($"\"{key}\"", StringComparison.Ordinal)
            && !(key.StartsWith("Nav", StringComparison.Ordinal) && SitePages.All.Any(page => key == $"Nav{page.Action}"))
            && !(key.StartsWith("Faq", StringComparison.Ordinal) && key.EndsWith("Text", StringComparison.Ordinal)
                && code.Contains($"\"{key[..^4]}\"", StringComparison.Ordinal)));
        Assert.Empty(unused);
    }

    [Fact]
    public void French_has_a_fixed_space_before_its_punctuation()
    {
        Assert.All(Read(".fr"), text => Assert.DoesNotMatch("[^\u00A0:/][?!;]|[^\u00A0]:(?!/)", text.Value));
    }

    [Fact]
    public void Every_picture_of_the_app_is_there_in_every_language_light_and_dark()
    {
        var pages = string.Join('\n', Directory
            .EnumerateFiles(Path.Combine(RunningSite.Project, "Views"), "*.cshtml", SearchOption.AllDirectories)
            .Select(File.ReadAllText));
        var expected = Regex.Matches(pages, "new Device\\(\"([a-z-]+)\"").Select(match => match.Groups[1].Value).Distinct()
            .SelectMany(picture => SiteLanguages.All.SelectMany(language =>
                new[] { "light", "dark" }.Select(theme => $"{picture}-{language.Code}-{theme}.webp")))
            .Order(StringComparer.Ordinal);

        var there = Directory.EnumerateFiles(Path.Combine(RunningSite.Project, "wwwroot", "images", "app"))
            .Select(Path.GetFileName).Order(StringComparer.Ordinal);
        Assert.Equal(expected, there!);
        Assert.All(SiteLanguages.All, language => Assert.True(File.Exists(
            Path.Combine(RunningSite.Project, "wwwroot", "images", "share", $"share-{language.Code}.jpg"))));
    }

    [Fact]
    public void Every_colour_name_that_is_used_exists_and_dark_changes_only_known_ones()
    {
        var css = File.ReadAllText(Path.Combine(RunningSite.Project, "wwwroot", "css", "site.css"));
        var light = Names(Regex.Match(css, @":root \{(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value);
        var dark = Names(Regex.Match(css, @":root\[data-theme=""dark""\] \{(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value);

        Assert.NotEmpty(dark);
        Assert.Empty(dark.Except(light));
        Assert.Empty(Regex.Matches(css, @"var\((--[a-z-]+)").Select(match => match.Groups[1].Value).Except(light));
    }

    private static HashSet<string> Names(string block) =>
        Regex.Matches(block, @"(--[a-z-]+):").Select(match => match.Groups[1].Value).ToHashSet();

    private static string Places(string text) =>
        string.Join(',', Regex.Matches(text, @"\{\d\}").Select(match => match.Value).Order(StringComparer.Ordinal));

    private static Dictionary<string, string> Read(string language) => XDocument
        .Load(Path.Combine(RunningSite.Project, "Resources", $"SiteTexts{language}.resx")).Root!
        .Elements("data")
        .ToDictionary(text => text.Attribute("name")!.Value, text => text.Element("value")!.Value);

    [GeneratedRegex("L\\[\"(\\w+)\"")]
    private static partial Regex Asked();
}
