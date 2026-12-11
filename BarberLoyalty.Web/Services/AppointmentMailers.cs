using System.Globalization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

public enum AppointmentMail
{
    Booked,
    CancelledByCustomer,
    CancelledByShop,

    // The platform switched the shop off, so the customer cannot book another time there.
    CancelledShopDisabled,
}

// Tells a customer by email what happened to an appointment.
public interface IAppointmentMailer
{
    // False when the email could not be sent. A mailer writes the reason to the log and does not
    // throw: the booking or the cancellation stands. shopName is that of the shop the appointment
    // is at, homeAddress that of a private visit, and barber the name of who it is with, when the
    // shop lists its barbers.
    Task<bool> SendAsync(
        string email,
        string shopName,
        AppointmentMail mail,
        DateOnly day,
        TimeOnly start,
        string language,
        string? homeAddress = null,
        string? barber = null);
}

// For development only: the email appears as a line in the console.
public sealed class ConsoleAppointmentMailer(ILogger<ConsoleAppointmentMailer> logger) : IAppointmentMailer
{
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
        logger.LogInformation(
            "Appointment email for {Email} from {Shop}: {Mail}, {Day:yyyy-MM-dd} at {Start:HH:mm} ({Language}){Barber}{PrivateVisit}",
            email, shopName, mail, day, start, language,
            barber is null ? "" : $", with {barber}",
            homeAddress is null ? "" : ", private visit");
        return Task.FromResult(true);
    }
}

// Everywhere else, while no email service is set up.
public sealed class MissingAppointmentMailer(ILogger<MissingAppointmentMailer> logger) : IAppointmentMailer
{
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
        logger.LogError("An appointment email could not be sent: set Brevo:ApiKey and Brevo:SenderEmail.");
        return Task.FromResult(false);
    }
}

// Sends the email through Brevo. No links in it: a link would open in the browser, where the
// customer may not be signed in, and not in the installed app.
public sealed class BrevoAppointmentMailer(
    HttpClient http,
    IOptions<BrevoOptions> brevo,
    IStringLocalizer<SharedResource> L,
    ILogger<BrevoAppointmentMailer> logger) : IAppointmentMailer
{
    public Task<bool> SendAsync(
        string email,
        string shopName,
        AppointmentMail mail,
        DateOnly day,
        TimeOnly start,
        string language,
        string? homeAddress = null,
        string? barber = null) =>
        BrevoEmail.SendAsync(
            http,
            brevo.Value,
            logger,
            Write(email, shopName, mail, day, start, language, homeAddress, barber),
            what: "an appointment email");

    // The email in the language of the booking, whoever caused it.
    private BrevoEmail Write(
        string email,
        string shopName,
        AppointmentMail mail,
        DateOnly day,
        TimeOnly start,
        string language,
        string? homeAddress,
        string? barber)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var culture = CultureInfo.GetCultureInfo(Languages.IsSupported(language) ? language : Languages.Default);
        (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, culture);
        try
        {
            var name = ShopNames.Shown(shopName, L);
            var date = day.ToString(L["AppointmentDayFormat"].Value);
            var time = start.ToString("HH:mm");
            var (subject, intro, advice) = mail switch
            {
                AppointmentMail.Booked => ("BookedEmailSubject", "BookedEmailIntro", "BookedEmailAdvice"),
                AppointmentMail.CancelledByCustomer =>
                    ("CancelledEmailSubject", "CancelledEmailIntro", "CancelledEmailAdvice"),
                AppointmentMail.CancelledByShop =>
                    ("CancelledEmailSubject", "ShopCancelledEmailIntro", "ShopCancelledEmailAdvice"),
                AppointmentMail.CancelledShopDisabled =>
                    ("CancelledEmailSubject", "ShopCancelledEmailIntro", "ShopDisabledEmailAdvice"),
                _ => throw new ArgumentOutOfRangeException(nameof(mail), mail, "Unknown email."),
            };

            // Only the confirmation says where the barber comes to: after a cancellation it is of no use.
            var privateVisit = mail == AppointmentMail.Booked && homeAddress is not null
                ? BrevoEmail.Paragraph(L["PrivateVisitEmailLine", homeAddress])
                : "";

            return new BrevoEmail(
                name,
                email,
                L[subject, date, time],
                BrevoEmail.Paragraph(L[intro, name]) +
                BrevoEmail.Paragraph(L["AppointmentDateAndTime", date, time]) +
                (barber is null ? "" : BrevoEmail.Paragraph(L["AppointmentWithBarber", barber])) +
                privateVisit +
                BrevoEmail.Paragraph(L[advice]));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }
}
