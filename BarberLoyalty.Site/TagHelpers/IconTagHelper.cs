using Microsoft.AspNetCore.Razor.TagHelpers;

namespace BarberLoyalty.Site.TagHelpers;

// <icon name="calendar" /> draws one of the line icons of the app, in the colour of the text around
// it. An icon always stands next to a text that says the same, so a screen reader skips it.
[HtmlTargetElement("icon", Attributes = "name", TagStructure = TagStructure.NormalOrSelfClosing)]
public sealed class IconTagHelper : TagHelper
{
    // Drawn on a square of 24 by 24.
    private static readonly Dictionary<string, string> Drawings = new(StringComparer.Ordinal)
    {
        ["calendar"] = "<rect x=\"3.5\" y=\"5\" width=\"17\" height=\"15.5\" rx=\"2.5\"/><path d=\"M3.5 10h17M8 3v4M16 3v4\"/>",
        ["check"] = "<path d=\"M5 12.5 10 17.5 19.5 7\"/>",
        ["home"] = "<path d=\"M4 11l8-7 8 7M6 9.5V20h12V9.5M10 20v-5h4v5\"/>",
        ["mail"] = "<rect x=\"3\" y=\"5.5\" width=\"18\" height=\"13\" rx=\"2.5\"/><path d=\"M4 7.5l8 6 8-6\"/>",
        ["moon"] = "<path d=\"M20.5 14.2A8.7 8.7 0 0 1 9.8 3.5a8.7 8.7 0 1 0 10.7 10.7z\"/>",
        ["next"] = "<path d=\"M5 12h14M13 6l6 6-6 6\"/>",
        ["phone"] = "<rect x=\"7\" y=\"2.5\" width=\"10\" height=\"19\" rx=\"2.5\"/><path d=\"M10.5 18.5h3\"/>",
        ["scissors"] = "<circle cx=\"6\" cy=\"6.5\" r=\"2.5\"/><circle cx=\"6\" cy=\"17.5\" r=\"2.5\"/><path d=\"M8.2 8 20 17M8.2 16 20 7\"/>",
        ["shop"] = "<path d=\"M5 12.5V20h14v-7.5M3.5 9 5 4h14l1.5 5a2.8 2.8 0 0 1-5.6 0 2.9 2.9 0 0 1-5.8 0 2.8 2.8 0 0 1-5.6 0z\"/>",
        ["speech"] = "<path d=\"M4 5.5h16v11H11l-4.5 3.5v-3.5H4z\"/><path d=\"M8 9.5h8M8 12.5h5\"/>",
        ["sun"] = "<circle cx=\"12\" cy=\"12\" r=\"4\"/><path d=\"M12 2.5V5M12 19v2.5M2.5 12H5M19 12h2.5M5.3 5.3 7 7M17 17l1.7 1.7M18.7 5.3 17 7M7 17l-1.7 1.7\"/>",
        ["tablet"] = "<rect x=\"2.5\" y=\"5\" width=\"19\" height=\"14\" rx=\"2.5\"/><path d=\"M18.5 11v2\"/>",
        ["users"] = "<circle cx=\"9\" cy=\"8\" r=\"3.5\"/><path d=\"M2.5 20c.6-3.7 3.2-5.5 6.5-5.5s5.9 1.8 6.5 5.5M15.5 4.8a3.5 3.5 0 0 1 0 6.4M18 14.9c2 .8 3.2 2.5 3.5 5.1\"/>",
    };

    public string Name { get; set; } = "";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", $"icon icon-{Name}");
        output.Attributes.SetAttribute("viewBox", "0 0 24 24");
        output.Attributes.SetAttribute("aria-hidden", "true");
        output.Attributes.SetAttribute("focusable", "false");
        // An unknown name is a mistake in a page: better an error than an empty place.
        output.Content.SetHtmlContent(Drawings[Name]);
    }
}
