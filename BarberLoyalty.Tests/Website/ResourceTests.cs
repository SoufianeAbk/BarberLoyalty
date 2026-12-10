using System.Text.RegularExpressions;
using System.Xml.Linq;
using BarberLoyalty.Web;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Tests.Website;

public partial class ResourceTests
{
    // L["Key"] and L["Key", value].
    [GeneratedRegex("""\bL\["(?<key>\w+)"[\],]""")]
    private static partial Regex TextKey();

    // {0} and {1}, which the app fills in.
    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Blank();

    [Fact]
    public void Every_text_used_by_a_page_is_in_the_resource_file()
    {
        // Views and controllers, in the main site and in its areas.
        var keys = new[] { "Areas", "Controllers", "Views" }
            .Select(folder => Path.Combine(TestPaths.WebProject, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs*", SearchOption.AllDirectories))
            .SelectMany(file => TextKey().Matches(File.ReadAllText(file)))
            .Select(match => match.Groups["key"].Value)
            .Distinct()
            .ToList();

        using var english = new SpokenLanguage(Languages.Default);
        var localizer = Localizer();

        Assert.NotEmpty(keys);
        Assert.DoesNotContain(keys, key => localizer[key].ResourceNotFound);
    }

    // A missing translation would silently show English, so the files are compared themselves.
    [Theory]
    [InlineData("nl")]
    [InlineData("fr")]
    public void Every_text_has_a_translation_with_the_same_blanks_to_fill(string language)
    {
        var english = Texts("SharedResource.resx");
        var translated = Texts($"SharedResource.{language}.resx");

        Assert.Equal(english.Keys.Order(StringComparer.Ordinal), translated.Keys.Order(StringComparer.Ordinal));
        Assert.All(english, text =>
        {
            Assert.False(string.IsNullOrWhiteSpace(translated[text.Key]), $"{text.Key} is empty.");
            Assert.True(
                Blanks(text.Value).SequenceEqual(Blanks(translated[text.Key])),
                $"{text.Key} does not have the same blanks as the English text.");
        });
    }

    [Fact]
    public void Every_language_of_the_app_is_looked_up_in_its_own_file()
    {
        var signOut = new Dictionary<string, string> { ["en"] = "Sign out", ["nl"] = "Afmelden", ["fr"] = "Déconnexion" };
        Assert.Equal(signOut.Keys.Order(), Languages.All.Select(language => language.Code).Order());

        foreach (var (language, text) in signOut)
        {
            using var spoken = new SpokenLanguage(language);
            Assert.Equal(text, Localizer()["SignOut"].Value);
        }
    }

    // Looks texts up the same way the app does.
    private static IStringLocalizer Localizer() =>
        new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                NullLoggerFactory.Instance)
            .Create(typeof(SharedResource));

    private static Dictionary<string, string> Texts(string file) =>
        XDocument.Load(Path.Combine(TestPaths.WebProject, "Resources", file))
            .Root!.Elements("data")
            .ToDictionary(data => data.Attribute("name")!.Value, data => data.Element("value")!.Value);

    private static IEnumerable<string> Blanks(string text) =>
        Blank().Matches(text).Select(match => match.Value).Order(StringComparer.Ordinal);
}
