using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Data;

// A barbershop that asked to join the platform, and is not a shop yet. The platform admin
// approves it, which makes it a shop run by the account that asked, or turns it down. Either way
// the request is then deleted. An account has one at most.
public class ShopRequest
{
    public int Id { get; set; }

    // Who asked. Deleting the account deletes the request.
    public required string AccountId { get; set; }

    [MaxLength(Shop.MaxNameLength)]
    public required string Name { get; set; }

    [MaxLength(Shop.MaxAddressLength)]
    public required string Address { get; set; }

    [MaxLength(Shop.MaxPhoneLength)]
    public required string Phone { get; set; }

    // The language they asked in, so that the answer is in that language too.
    [MaxLength(8)]
    public required string Language { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
