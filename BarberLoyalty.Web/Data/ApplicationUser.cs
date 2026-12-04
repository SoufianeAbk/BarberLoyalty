using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace BarberLoyalty.Web.Data;

// An account. Customers register with a name and an email address.
public class ApplicationUser : IdentityUser
{
    [PersonalData]
    [MaxLength(100)]
    public string Name { get; set; } = "";
}
