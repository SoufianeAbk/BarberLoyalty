using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Site.Models;

// What a barbershop fills in to reach us. The names of the messages are keys of SiteTexts.
public sealed class ContactForm
{
    public const int MaxName = 100;
    public const int MaxEmail = 254;
    public const int MaxMessage = 3000;

    [Required(ErrorMessage = "NameRequired")]
    [StringLength(MaxName, ErrorMessage = "TextTooLong")]
    public string? Name { get; set; }

    [StringLength(MaxName, ErrorMessage = "TextTooLong")]
    public string? Shop { get; set; }

    [Required(ErrorMessage = "EmailRequired")]
    [StringLength(MaxEmail, ErrorMessage = "TextTooLong")]
    [EmailAddress(ErrorMessage = "EmailWrong")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "MessageRequired")]
    [StringLength(MaxMessage, ErrorMessage = "TextTooLong")]
    public string? Message { get; set; }

    // A field that people do not see. Programs that fill in every form do.
    public string? Website { get; set; }
}
