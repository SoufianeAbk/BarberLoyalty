using System.Globalization;

namespace BarberLoyalty.Web.Services;

// The one or two letters in the round picture of a person. The app keeps no photos.
public static class Initials
{
    public static string Of(string? name)
    {
        var words = (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length switch
        {
            0 => "?",
            1 => First(words[0]),
            _ => First(words[0]) + First(words[^1]),
        };
    }

    // A whole character, also one that takes more than one place in the text, such as an emoji.
    private static string First(string word) =>
        StringInfo.GetNextTextElement(word).ToUpper(CultureInfo.CurrentCulture);
}
