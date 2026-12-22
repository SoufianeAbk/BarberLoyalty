using System.Buffers.Binary;
using System.Text.Json;

namespace BarberLoyalty.Tests.Website;

public class ManifestTests
{
    private static readonly JsonElement Manifest = JsonDocument
        .Parse(File.ReadAllText(Path.Combine(TestPaths.WebRoot, "manifest.webmanifest")))
        .RootElement;

    [Fact]
    public void App_opens_standalone_on_the_start_page()
    {
        Assert.Equal("Loyalty Card", Manifest.GetProperty("name").GetString());
        Assert.Equal("Loyalty Card", Manifest.GetProperty("short_name").GetString());
        Assert.Equal("/", Manifest.GetProperty("start_url").GetString());
        Assert.Equal("standalone", Manifest.GetProperty("display").GetString());
    }

    // The first thing the installed app shows, before the page is there. White would flash.
    [Fact]
    public void App_starts_on_the_black_and_red_of_the_dark_theme()
    {
        var styles = File.ReadAllText(Path.Combine(TestPaths.WebRoot, "css", "site.css"));
        var dark = styles[styles.IndexOf("\n[data-bs-theme=\"dark\"] {", StringComparison.Ordinal)..];

        Assert.Contains($"--page: {Manifest.GetProperty("background_color").GetString()};", dark[..dark.IndexOf("\n}", StringComparison.Ordinal)]);
        Assert.Equal("#b50010", Manifest.GetProperty("theme_color").GetString());
    }

    [Theory]
    [InlineData("192x192", "any")]
    [InlineData("512x512", "any")]
    [InlineData("512x512", "maskable")]
    public void Lists_the_icons_needed_to_install(string sizes, string purpose)
    {
        Assert.Contains(Manifest.GetProperty("icons").EnumerateArray(), icon =>
            icon.GetProperty("sizes").GetString() == sizes &&
            icon.GetProperty("purpose").GetString() == purpose);
    }

    [Fact]
    public void Every_icon_exists_and_has_the_size_it_claims()
    {
        foreach (var icon in Manifest.GetProperty("icons").EnumerateArray())
        {
            var (width, height) = ReadPngSize(icon.GetProperty("src").GetString()!);
            Assert.Equal(icon.GetProperty("sizes").GetString(), $"{width}x{height}");
        }
    }

    [Fact]
    public void Iphone_home_screen_icon_is_180_by_180()
    {
        Assert.Equal((180, 180), ReadPngSize("/icons/apple-touch-icon.png"));
    }

    private static (int Width, int Height) ReadPngSize(string url)
    {
        var bytes = File.ReadAllBytes(Path.Combine(TestPaths.WebRoot, url.TrimStart('/')));

        // A PNG starts with an 8-byte signature, then the IHDR chunk that holds width and height.
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], bytes[..8]);
        return (
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)),
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
    }
}
