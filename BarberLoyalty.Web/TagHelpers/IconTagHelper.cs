using Microsoft.AspNetCore.Razor.TagHelpers;

namespace BarberLoyalty.Web.TagHelpers;

// <icon name="clock" /> draws one of the app's own line icons, in the colour of the text around it.
// They are written into the page itself, so there is no file to load and nothing comes from another
// site. An icon always stands next to a text that says the same, so a screen reader skips it.
[HtmlTargetElement("icon", Attributes = "name", TagStructure = TagStructure.NormalOrSelfClosing)]
public sealed class IconTagHelper : TagHelper
{
    // Drawn on a square of 24 by 24.
    private static readonly Dictionary<string, string> Drawings = new(StringComparer.Ordinal)
    {
        ["back"] = "<path d=\"M19 12H5M11 6l-6 6 6 6\"/>",
        ["bolt"] = "<path d=\"M13 3 5 13.5h6L10 21l9-11h-6.2z\"/>",
        ["calendar"] = "<rect x=\"3.5\" y=\"5\" width=\"17\" height=\"15.5\" rx=\"2.5\"/><path d=\"M3.5 10h17M8 3v4M16 3v4\"/>",
        ["card"] = "<rect x=\"3\" y=\"5\" width=\"18\" height=\"14\" rx=\"2.5\"/><path d=\"M3 10h18M7 15h4\"/>",
        ["check"] = "<path d=\"M5 12.5 10 17.5 19.5 7\"/>",
        ["clock"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 7v5l3.2 2\"/>",
        ["gift"] = "<path d=\"M4.5 11v9h15v-9M3 7.5h18V11H3zM12 7.5V20M12 7.5c-3 0-4.5-1.2-4.5-2.5S9 3 10 3.7s2 3.8 2 3.8 1-3 2-3.8 2.5 0 2.5 1.3-1.5 2.5-4.5 2.5\"/>",
        ["home"] = "<path d=\"M4 11l8-7 8 7M6 9.5V20h12V9.5M10 20v-5h4v5\"/>",
        ["mail"] = "<rect x=\"3\" y=\"5.5\" width=\"18\" height=\"13\" rx=\"2.5\"/><path d=\"M4 7.5l8 6 8-6\"/>",
        ["moon"] = "<path d=\"M20.5 14.2A8.7 8.7 0 0 1 9.8 3.5a8.7 8.7 0 1 0 10.7 10.7z\"/>",
        ["next"] = "<path d=\"M5 12h14M13 6l6 6-6 6\"/>",
        ["pin"] = "<path d=\"M12 21s6.5-5.7 6.5-11a6.5 6.5 0 0 0-13 0C5.5 15.3 12 21 12 21z\"/><circle cx=\"12\" cy=\"10\" r=\"2.4\"/>",
        ["scan"] = "<path d=\"M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M7 12h10\"/>",
        ["scissors"] = "<circle cx=\"6\" cy=\"6.5\" r=\"2.5\"/><circle cx=\"6\" cy=\"17.5\" r=\"2.5\"/><path d=\"M8.2 8 20 17M8.2 16 20 7\"/>",
        ["search"] = "<circle cx=\"11\" cy=\"11\" r=\"6.5\"/><path d=\"M16 16l4.5 4.5\"/>",
        ["settings"] = "<path d=\"M4 7h9M17 7h3M4 17h3M11 17h9\"/><circle cx=\"15\" cy=\"7\" r=\"2\"/><circle cx=\"9\" cy=\"17\" r=\"2\"/>",
        ["shop"] = "<path d=\"M5 12.5V20h14v-7.5M3.5 9 5 4h14l1.5 5a2.8 2.8 0 0 1-5.6 0 2.9 2.9 0 0 1-5.8 0 2.8 2.8 0 0 1-5.6 0z\"/>",
        ["sign-out"] = "<path d=\"M14 4H6.5A1.5 1.5 0 0 0 5 5.5v13A1.5 1.5 0 0 0 6.5 20H14M10 12h10M16.5 8.5 20 12l-3.5 3.5\"/>",
        ["star"] = "<path d=\"M12 3.5l2.6 5.4 5.9.8-4.3 4.1 1 5.9-5.2-2.8-5.2 2.8 1-5.9-4.3-4.1 5.9-.8z\"/>",
        ["sun"] = "<circle cx=\"12\" cy=\"12\" r=\"4\"/><path d=\"M12 2.5V5M12 19v2.5M2.5 12H5M19 12h2.5M5.3 5.3 7 7M17 17l1.7 1.7M18.7 5.3 17 7M7 17l-1.7 1.7\"/>",
        ["tag"] = "<path d=\"M12.5 3.5h6a2 2 0 0 1 2 2v6L12 20a2 2 0 0 1-2.8 0L4 14.8A2 2 0 0 1 4 12z\"/><circle cx=\"16\" cy=\"8\" r=\"1.4\"/>",
        ["user"] = "<circle cx=\"12\" cy=\"8\" r=\"4\"/><path d=\"M4.5 20.5c.8-4 3.8-6 7.5-6s6.7 2 7.5 6\"/>",
        ["users"] = "<circle cx=\"9\" cy=\"8\" r=\"3.5\"/><path d=\"M2.5 20c.6-3.7 3.2-5.5 6.5-5.5s5.9 1.8 6.5 5.5M15.5 4.8a3.5 3.5 0 0 1 0 6.4M18 14.9c2 .8 3.2 2.5 3.5 5.1\"/>",
    };

    public string Name { get; set; } = "";

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "icon");
        output.Attributes.SetAttribute("viewBox", "0 0 24 24");
        output.Attributes.SetAttribute("aria-hidden", "true");
        output.Attributes.SetAttribute("focusable", "false");
        // An unknown name is a mistake in a page: better an error than an empty place.
        output.Content.SetHtmlContent(Drawings[Name]);
    }
}
