using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Data;

// Someone who cuts hair at a shop, with an agenda of their own that customers can choose. A shop
// that lists none has one agenda with no name. Not the same as who may sign in to run the shop
// (ShopAdmin).
public class Barber : IShopData
{
    public const int MaxNameLength = 50;

    public int Id { get; set; }

    public int ShopId { get; set; }

    // As customers see it when they book.
    [MaxLength(MaxNameLength)]
    public required string Name { get; set; }

    // The days of the week this barber never works: one bit for each, as DayOfWeek numbers them.
    public int DaysOff { get; set; }

    public bool HasDayOff(DayOfWeek day) => (DaysOff & (1 << (int)day)) != 0;

    public static int DaysOffOf(IEnumerable<DayOfWeek> days) =>
        days.Aggregate(0, (all, day) => all | (1 << (int)day));
}
