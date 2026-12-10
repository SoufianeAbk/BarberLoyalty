using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Services;

// The texts about the free visit of a shop. A shop that wrote what it gives (Shop.Reward) has it
// named in them. Without that (null) they say what every shop starts with: a haircut and a gift.
public static class Rewards
{
    // When the free visit happens.
    public static string FreeVisit(string? reward, IStringLocalizer<SharedResource> texts) =>
        reward is null ? texts["FreeVisit"].Value : texts["FreeVisitReward", reward].Value;

    // On a full card.
    public static string NextVisitFree(string? reward, IStringLocalizer<SharedResource> texts) =>
        reward is null ? texts["NextVisitFree"].Value : texts["NextVisitFreeReward", reward].Value;

    // On a card that needs this many more visits to be full.
    public static string ToGo(int visits, string? reward, IStringLocalizer<SharedResource> texts)
    {
        if (reward is null)
        {
            return visits == 1 ? texts["CardToGoOne"].Value : texts["CardToGoMany", visits].Value;
        }

        return visits == 1
            ? texts["CardToGoOneReward", reward].Value
            : texts["CardToGoManyReward", visits, reward].Value;
    }
}
