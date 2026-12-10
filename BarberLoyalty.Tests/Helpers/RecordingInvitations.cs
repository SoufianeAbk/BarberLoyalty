using System.Collections.Concurrent;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Helpers;

internal sealed record SentInvitation(string Email, string ShopName, string AppAddress);

// Keeps the invitations for barbers instead of sending them. Set Works to false for a mail
// service that is down.
internal sealed class RecordingInvitations : IInvitationMailer
{
    public ConcurrentQueue<SentInvitation> Sent { get; } = new();

    public bool Works { get; set; } = true;

    public Task<bool> SendAsync(string email, string shopName, string appAddress)
    {
        Sent.Enqueue(new SentInvitation(email, shopName, appAddress));
        return Task.FromResult(Works);
    }
}
