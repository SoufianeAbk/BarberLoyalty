using BarberLoyalty.Web.Data;

namespace BarberLoyalty.Web.Services;

// The address that a customer gives for a private visit, where the barber comes to them.
public static class HomeAddress
{
    // The address as one tidy line: no line breaks, tabs or other control characters, and no doubled
    // spaces. Null when nothing was filled in, or when it is too long to be an address.
    public static string? Clean(string? typed)
    {
        if (typed is null)
        {
            return null;
        }

        var readable = new string(typed.Where(letter => !char.IsControl(letter) || char.IsWhiteSpace(letter)).ToArray());
        var line = string.Join(' ', readable.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return line.Length is > 0 and <= Appointment.MaxAddressLength ? line : null;
    }
}
