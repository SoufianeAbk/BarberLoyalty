using System.Text;

namespace BarberLoyalty.Web.Services;

// The name a customer types, made tidy: no spaces at the ends, one space between words, and
// no control characters.
public static class CustomerName
{
    // The length of the Name column in the database.
    public const int MaxLength = 100;

    public static string Clean(string? typed)
    {
        if (typed is null)
        {
            return "";
        }

        var name = new StringBuilder(typed.Length);
        var spaceNeeded = false;

        foreach (var character in typed)
        {
            // A tab or a line break inside a name is just a space.
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                spaceNeeded = name.Length > 0;
                continue;
            }

            if (spaceNeeded)
            {
                name.Append(' ');
                spaceNeeded = false;
            }

            name.Append(character);
        }

        return name.ToString();
    }
}
