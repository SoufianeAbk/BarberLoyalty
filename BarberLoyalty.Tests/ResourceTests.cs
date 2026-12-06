using System.Text.RegularExpressions;
using BarberLoyalty.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Tests;

public partial class ResourceTests
{
    // L["Key"] and L["Key", value].
    [GeneratedRegex("""\bL\["(?<key>\w+)"[\],]""")]
    private static partial Regex TextKey();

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

        // Look the texts up the same way the app does.
        var localizer = new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                NullLoggerFactory.Instance)
            .Create(typeof(SharedResource));

        Assert.NotEmpty(keys);
        Assert.DoesNotContain(keys, key => localizer[key].ResourceNotFound);
    }
}
