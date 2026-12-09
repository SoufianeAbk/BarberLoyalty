namespace BarberLoyalty.Web.Controllers;

// Marks the pages of the customer side. The menu there is the customer's one, also for a barber
// who is a customer somewhere else.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class CustomerSideAttribute : Attribute;
