using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Services;

// The email addresses an account can have: plain letters, digits and signs only (ASCII). The
// database compares addresses loosely: it skips thousands of other characters and takes some
// for a plain letter. With one of those in it, an address with a mailbox of its own would find
// someone else's account, and the sign-in code would be sent to that mailbox.
public static class EmailAddresses
{
    public const int MaxLength = 256;

    public static bool IsValid(string email) =>
        email.Length <= MaxLength
        && email.All(character => character is > ' ' and <= '~')
        && new EmailAddressAttribute().IsValid(email);
}
