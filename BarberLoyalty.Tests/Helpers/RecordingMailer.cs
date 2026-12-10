using System.Collections.Concurrent;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Helpers;

internal sealed record SentAppointmentMail(
    string Email,
    AppointmentMail Mail,
    DateOnly Day,
    TimeOnly Start,
    string Language,
    string? HomeAddress = null,
    string ShopName = "",
    string? Barber = null);

// Keeps the emails about appointments instead of sending them. Set Works to false for a mail
// service that is down, or Throws for one that breaks its promise not to throw.
internal sealed class RecordingMailer : IAppointmentMailer
{
    public ConcurrentQueue<SentAppointmentMail> Sent { get; } = new();

    public bool Works { get; set; } = true;

    public bool Throws { get; set; }

    public Task<bool> SendAsync(
        string email,
        string shopName,
        AppointmentMail mail,
        DateOnly day,
        TimeOnly start,
        string language,
        string? homeAddress = null,
        string? barber = null)
    {
        if (Throws)
        {
            throw new InvalidOperationException("The mail service exploded.");
        }

        Sent.Enqueue(new SentAppointmentMail(email, mail, day, start, language, homeAddress, shopName, barber));
        return Task.FromResult(Works);
    }
}
