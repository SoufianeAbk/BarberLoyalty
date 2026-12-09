using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Models;

// All cards of a customer. Name is what to greet them with.
public sealed record CardsViewModel(string Name, string Email, IReadOnlyList<CardSummary> Cards);

// The card at one shop, with the first appointment there that is still to come.
public sealed record CardViewModel(CustomerDetails Card, Appointment? NextAppointment);
