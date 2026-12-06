using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;

namespace BarberLoyalty.Web.Services;

// Signing in with a code sent by email. There are no passwords.
public sealed class SignInService(
    UserManager<ApplicationUser> users, SignInCodeStore codes, ISignInCodeSender sender, AdminAccount admin)
{
    // Sends a code to an address that can sign in: an account, or the admin who has none yet.
    // Callers answer the same for every address, so nobody can find out who has an account.
    public async Task RequestCodeAsync(string email)
    {
        email = email.Trim();

        if (!admin.Matches(email) && await users.FindByEmailAsync(email) is null)
        {
            return;
        }

        if (codes.Create(users.NormalizeEmail(email)) is { } code)
        {
            await sender.SendAsync(email, code);
        }
    }

    // The account to sign in, or null when the code is not valid.
    public async Task<ApplicationUser?> VerifyAsync(string email, string code)
    {
        email = email.Trim();

        if (codes.Verify(users.NormalizeEmail(email), code) != SignInCodeResult.Accepted)
        {
            return null;
        }

        var user = await users.FindByEmailAsync(email);

        if (user is null)
        {
            // The account of the admin is made the first time. Customers register first.
            if (!admin.Matches(email))
            {
                return null;
            }

            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            ThrowIfFailed(await users.CreateAsync(user));
        }
        else if (!user.EmailConfirmed)
        {
            // The code proves that the address is theirs. A new security stamp ends
            // anything that was started with this account before the proof.
            user.EmailConfirmed = true;
            ThrowIfFailed(await users.UpdateSecurityStampAsync(user));
        }

        return user;
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "The account could not be saved: " + string.Join(" ", result.Errors.Select(error => error.Description)));
        }
    }
}
