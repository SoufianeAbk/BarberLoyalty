using System.Collections.Concurrent;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Helpers;

internal enum ShopMail
{
    // To whoever runs the platform: a barbershop asked to join.
    Received,

    // To whoever asked.
    Approved,
    TurnedDown,
}

internal sealed record SentShopMail(
    ShopMail Kind,
    string Email,
    string Language,
    string? ShopName = null,
    string? AppAddress = null,
    string? ContactEmail = null);

// Keeps the emails about barbershops that ask to join instead of sending them. Set Works to false
// for a mail service that is down.
internal sealed class RecordingShopMails : IShopRequestMailer
{
    public ConcurrentQueue<SentShopMail> Sent { get; } = new();

    public bool Works { get; set; } = true;

    public Task<bool> ReceivedAsync(string adminEmail, string language) =>
        Keep(new SentShopMail(ShopMail.Received, adminEmail, language));

    public Task<bool> ApprovedAsync(string email, string shopName, string appAddress, string language) =>
        Keep(new SentShopMail(ShopMail.Approved, email, language, shopName, appAddress));

    public Task<bool> TurnedDownAsync(string email, string shopName, string? contactEmail, string language) =>
        Keep(new SentShopMail(ShopMail.TurnedDown, email, language, shopName, ContactEmail: contactEmail));

    private Task<bool> Keep(SentShopMail mail)
    {
        Sent.Enqueue(mail);
        return Task.FromResult(Works);
    }
}
