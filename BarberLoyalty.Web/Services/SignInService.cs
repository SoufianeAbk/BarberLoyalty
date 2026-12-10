using BarberLoyalty.Web.Data;
using Microsoft.AspNetCore.Identity;

namespace BarberLoyalty.Web.Services;

// What became of asking for a code while registering.
public enum CodeRequestResult
{
    Sent,
    TooMany,
    NotSent,
}

// Registering and signing in with a code sent by email. There are no passwords.
public sealed class SignInService(
    UserManager<ApplicationUser> users,
    SignInCodeStore codes,
    ISignInCodeSender sender,
    PlatformAdminAccount platformAdmin,
    ShopAccess shops)
{
    // Sends a code to an address that can sign in: an account, or an admin who has none yet.
    // Callers answer the same for every address, so nobody can find out who has an account.
    public async Task RequestCodeAsync(string email)
    {
        email = email.Trim();
        // Checked here and not only by the page: no other address may ever be looked up.
        if (!EmailAddresses.IsValid(email))
        {
            return;
        }

        // Both are looked up for every address, so that the answer does not take longer for one.
        var hasAccount = await users.FindByEmailAsync(email) is not null;
        var isAdmin = await IsAdminAsync(email);
        if (!hasAccount && !isAdmin)
        {
            codes.CountRequest(users.NormalizeEmail(email));
            return;
        }

        if (codes.Create(users.NormalizeEmail(email)) is { } code)
        {
            // Not awaited: sending takes a moment, and a slower answer for an address with an
            // account would give it away. The sender logs its own failures.
            _ = sender.SendAsync(email, code);
        }
    }

    // Sends a code to someone who registers. Nothing is stored about them yet: the account
    // is made when they type the code, which proves that the address is theirs.
    // An address that already has an account just gets a sign-in code and keeps its name,
    // so nobody can find out who has an account. TooMany when this address asked for too many
    // codes today, and NotSent when the email could not be sent, whoever the address belongs to.
    public async Task<CodeRequestResult> RegisterAsync(string name, string email)
    {
        email = email.Trim();
        name = CustomerName.Clean(name);
        if (name.Length is 0 or > CustomerName.MaxLength)
        {
            throw new ArgumentException("A name has 1 to " + CustomerName.MaxLength + " characters.", nameof(name));
        }

        if (!EmailAddresses.IsValid(email))
        {
            throw new ArgumentException("An account cannot have this email address.", nameof(email));
        }

        var isNew = await users.FindByEmailAsync(email) is null;
        if (codes.Create(users.NormalizeEmail(email), isNew ? name : null) is not { } code)
        {
            return CodeRequestResult.TooMany;
        }

        return await sender.SendAsync(email, code) ? CodeRequestResult.Sent : CodeRequestResult.NotSent;
    }

    // The account to sign in, or null when the code is not valid.
    public async Task<ApplicationUser?> VerifyAsync(string email, string code)
    {
        email = email.Trim();

        if (!EmailAddresses.IsValid(email)
            || codes.Verify(users.NormalizeEmail(email), code, out var name) != SignInCodeResult.Accepted)
        {
            return null;
        }

        var user = await users.FindByEmailAsync(email);

        if (user is null)
        {
            // The account is made now: an admin's the first time, and a customer's
            // after registering. Anyone else has to register first.
            if (name is null && !await IsAdminAsync(email))
            {
                return null;
            }

            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, Name = name ?? "" };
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

    // The platform admin and whoever runs a shop can sign in without registering first.
    private async Task<bool> IsAdminAsync(string email) =>
        await shops.RunsAShopAsync(email) || platformAdmin.Matches(email);

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "The account could not be saved: " + string.Join(" ", result.Errors.Select(error => error.Description)));
        }
    }
}
