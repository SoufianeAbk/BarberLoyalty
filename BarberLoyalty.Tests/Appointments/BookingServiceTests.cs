using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests.Appointments;

// Booking and cancelling against a real database. The agenda is one for the whole shop, so
// these tests have a database of their own and each starts with an empty one.
public class BookingServiceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    // The clock starts on Monday 15 June 2026 at 10:00 in Brussels.
    private static readonly DateOnly Monday = new(2026, 6, 15);
    private static readonly DateOnly Tuesday = Monday.AddDays(1);

    private readonly TestShop shop = new(database);
    private readonly RecordingMailer mail = new();

    public async Task InitializeAsync()
    {
        await using var db = database.CreateContext();
        await db.Appointments.ExecuteDeleteAsync();
        await db.ClosedDays.ExecuteDeleteAsync();
        await db.OpeningHours.ExecuteDeleteAsync();
        await db.BookingSettings.ExecuteDeleteAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ---- What a customer can choose

    [Fact]
    public async Task Nothing_can_be_booked_before_the_barber_has_set_opening_hours()
    {
        var customer = await shop.AddCustomerAsync();

        Assert.Empty(await BookableAsync());
        Assert.Equal(BookingStatus.NotFree, (await BookAsync(customer, Tuesday, "09:00")).Status);
    }

    [Fact]
    public async Task A_customer_sees_the_free_times_of_the_open_days_in_the_coming_four_weeks()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);

        var days = await BookableAsync();

        Assert.Equal([Tuesday, Tuesday.AddDays(7), Tuesday.AddDays(14), Tuesday.AddDays(21)], days.Select(d => d.Day));
        Assert.Equal(
            ["09:00", "09:30", "10:00", "10:30", "11:00", "11:30", "13:00", "13:30"],
            days[0].Times.Select(time => time.ToString("HH:mm")));
    }

    [Fact]
    public async Task Today_only_offers_times_that_are_at_least_an_hour_ahead()
    {
        await OpenOnAsync(DayOfWeek.Monday);

        var today = (await BookableAsync())[0];

        // It is 10:00, so 11:00 is the first.
        Assert.Equal(Monday, today.Day);
        Assert.Equal("11:00", today.Times[0].ToString("HH:mm"));
    }

    // ---- Booking

    [Fact]
    public async Task Booking_stores_the_appointment_and_sends_a_confirmation()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();

        var result = await BookAsync(customer, Tuesday, "09:30", "nl");

        Assert.Equal(new BookingResult(BookingStatus.Booked), result);
        var appointment = Assert.Single(await UpcomingAsync(customer));
        Assert.Equal((Tuesday, At("09:30"), At("10:00")), (appointment.Day, appointment.StartsAt, appointment.EndsAt));
        var sent = Assert.Single(mail.Sent);
        Assert.Equal(await EmailOfAsync(customer), sent.Email);
        Assert.Equal(
            (AppointmentMail.Booked, Tuesday, At("09:30"), "nl"), (sent.Mail, sent.Day, sent.Start, sent.Language));
    }

    [Fact]
    public async Task A_booked_time_is_gone_for_everyone_else()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var first = await shop.AddCustomerAsync();
        var second = await shop.AddCustomerAsync();
        await BookAsync(first, Tuesday, "09:30");

        var result = await BookAsync(second, Tuesday, "09:30");

        Assert.Equal(BookingStatus.NotFree, result.Status);
        Assert.DoesNotContain(At("09:30"), (await BookableAsync())[0].Times);
        Assert.Empty(await UpcomingAsync(second));
        Assert.Single(mail.Sent);
    }

    [Fact]
    public async Task Pressing_the_button_twice_keeps_one_appointment_and_sends_one_email()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:30");

        var again = await BookAsync(customer, Tuesday, "09:30");

        Assert.Equal(BookingStatus.AlreadyYours, again.Status);
        Assert.Single(await UpcomingAsync(customer));
        Assert.Single(mail.Sent);
    }

    [Fact]
    public async Task A_customer_can_have_two_appointments_waiting_at_the_most()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00");
        await BookAsync(customer, Tuesday.AddDays(7), "09:00");

        Assert.Equal(BookingStatus.TooMany, (await BookAsync(customer, Tuesday.AddDays(14), "09:00")).Status);

        // Once the first one has started it no longer counts.
        shop.Clock.MoveTo(ShopCalendar.At(Tuesday, At("09:10")));
        Assert.Equal(BookingStatus.Booked, (await BookAsync(customer, Tuesday.AddDays(14), "09:00")).Status);
    }

    [Theory]
    [InlineData(1, "08:30")] // before opening time
    [InlineData(1, "09:15")] // between two times
    [InlineData(1, "12:00")] // in the break
    [InlineData(1, "14:00")] // closing time
    [InlineData(0, "13:00")] // a closed day of the week
    [InlineData(-6, "09:00")] // last week
    [InlineData(36, "09:00")] // more than four weeks ahead
    public async Task Only_the_offered_times_can_be_booked(int daysFromMonday, string time)
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();

        var result = await BookAsync(customer, Monday.AddDays(daysFromMonday), time);

        Assert.Equal(BookingStatus.NotFree, result.Status);
        Assert.Empty(await UpcomingAsync(customer));
        Assert.Empty(mail.Sent);
    }

    // Makes sure the other booking lands exactly between the checks and the save, which two
    // bookings at the same time only do by chance.
    [Fact]
    public async Task A_time_taken_by_someone_else_during_the_booking_is_refused()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var slow = await shop.AddCustomerAsync();
        var fast = await shop.AddCustomerAsync();

        var result = await BookAsync(slow, Tuesday, "09:00", "en", new BeforeSaving(() => BookAsync(fast, Tuesday, "09:00")));

        Assert.Equal(BookingStatus.NotFree, result.Status);
        Assert.Empty(await UpcomingAsync(slow));
        Assert.Single(await UpcomingAsync(fast));
        Assert.Single(mail.Sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task When_the_email_cannot_be_sent_the_booking_stands(bool throws)
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        mail.Works = false;
        mail.Throws = throws;

        var result = await BookAsync(customer, Tuesday, "09:00");

        Assert.Equal(new BookingResult(BookingStatus.Booked, Mailed: false), result);
        Assert.Single(await UpcomingAsync(customer));
    }

    // ---- Private visits: the barber goes to the customer

    [Fact]
    public async Task A_private_visit_keeps_a_tidy_address_and_the_confirmation_says_where_to_come()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();

        var result = await PrivateVisitAsync(customer, Tuesday, "09:30", "  Kerkstraat 1,\n 9000   Gent ");

        Assert.Equal(new BookingResult(BookingStatus.Booked), result);
        var appointment = Assert.Single(await UpcomingAsync(customer));
        Assert.Equal("Kerkstraat 1, 9000 Gent", appointment.HomeAddress);
        Assert.True(appointment.IsPrivateVisit);
        Assert.Equal("Kerkstraat 1, 9000 Gent", Assert.Single(mail.Sent).HomeAddress);
    }

    [Fact]
    public async Task A_visit_in_the_shop_has_no_address()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();

        await BookAsync(customer, Tuesday, "09:30");

        var appointment = Assert.Single(await UpcomingAsync(customer));
        Assert.Null(appointment.HomeAddress);
        Assert.False(appointment.IsPrivateVisit);
        Assert.Null(Assert.Single(mail.Sent).HomeAddress);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t")]
    public async Task A_private_visit_needs_an_address(string address)
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();

        var result = await PrivateVisitAsync(customer, Tuesday, "09:30", address);

        Assert.Equal(BookingStatus.BadAddress, result.Status);
        Assert.Empty(await UpcomingAsync(customer));
        Assert.Empty(mail.Sent);
        Assert.Contains(At("09:30"), (await BookableAsync())[0].Times);
    }

    [Fact]
    public async Task An_address_that_is_too_long_is_refused_and_not_cut_off()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();

        var tooLong = await PrivateVisitAsync(customer, Tuesday, "09:30", new string('a', Appointment.MaxAddressLength + 1));
        var longest = await PrivateVisitAsync(customer, Tuesday, "10:00", new string('b', Appointment.MaxAddressLength));

        Assert.Equal(BookingStatus.BadAddress, tooLong.Status);
        Assert.Equal(BookingStatus.Booked, longest.Status);
        Assert.Equal(new string('b', Appointment.MaxAddressLength), Assert.Single(await UpcomingAsync(customer)).HomeAddress);
    }

    [Fact]
    public async Task The_barber_sees_the_private_visits_to_come_with_the_first_one_first()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var anna = await shop.AddCustomerAsync("Anna");
        var bram = await shop.AddCustomerAsync("Bram");
        var chloe = await shop.AddCustomerAsync("Chloe");
        await PrivateVisitAsync(bram, Tuesday.AddDays(7), "10:00", "Zuidlaan 2, 9000 Gent");
        await PrivateVisitAsync(anna, Tuesday, "09:30", "Kerkstraat 1, 9000 Gent");
        // A visit in the shop is not one of them.
        await BookAsync(chloe, Tuesday, "10:00");

        var visits = await OnAgendaAsync(agenda => agenda.GetPrivateVisitsAsync());

        Assert.Equal(["Anna", "Bram"], visits.Select(visit => visit.CustomerName));
        Assert.Equal(
            ["Kerkstraat 1, 9000 Gent", "Zuidlaan 2, 9000 Gent"], visits.Select(visit => visit.Appointment!.HomeAddress));
    }

    [Fact]
    public async Task A_private_visit_that_is_over_is_no_longer_listed()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await PrivateVisitAsync(customer, Tuesday, "09:30", "Kerkstraat 1, 9000 Gent");

        shop.Clock.MoveTo(ShopCalendar.At(Tuesday, At("09:45")));
        Assert.Single(await OnAgendaAsync(agenda => agenda.GetPrivateVisitsAsync()));

        shop.Clock.MoveTo(ShopCalendar.At(Tuesday, At("10:00")));
        Assert.Empty(await OnAgendaAsync(agenda => agenda.GetPrivateVisitsAsync()));
    }

    // ---- Cancelling

    [Fact]
    public async Task A_customer_can_cancel_and_the_time_is_free_again()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00", "fr");
        var appointment = Assert.Single(await UpcomingAsync(customer));

        var result = await CancelAsync(customer, appointment.Id);

        Assert.Equal(new CancelResult(true), result);
        Assert.Empty(await UpcomingAsync(customer));
        Assert.Contains(At("09:00"), (await BookableAsync())[0].Times);
        var sent = mail.Sent.Last();
        Assert.Equal((AppointmentMail.CancelledByCustomer, "fr"), (sent.Mail, sent.Language));
        // A second tap finds nothing left to cancel.
        Assert.False((await CancelAsync(customer, appointment.Id)).Cancelled);
    }

    [Fact]
    public async Task An_appointment_that_has_started_cannot_be_cancelled_by_the_customer()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00");
        var appointment = Assert.Single(await UpcomingAsync(customer));
        shop.Clock.MoveTo(ShopCalendar.At(Tuesday, At("09:00")));

        Assert.False((await CancelAsync(customer, appointment.Id)).Cancelled);

        // It stays on their list until it is over.
        Assert.Single(await UpcomingAsync(customer));
        shop.Clock.MoveTo(ShopCalendar.At(Tuesday, At("09:30")));
        Assert.Empty(await UpcomingAsync(customer));
    }

    [Fact]
    public async Task A_customer_cannot_cancel_the_appointment_of_someone_else()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        var other = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00");
        var appointment = Assert.Single(await UpcomingAsync(customer));

        var result = await CancelAsync(other, appointment.Id);

        Assert.False(result.Cancelled);
        Assert.Single(await UpcomingAsync(customer));
        Assert.Single(mail.Sent);
    }

    [Fact]
    public async Task When_the_barber_cancels_the_customer_hears_it_in_the_language_they_booked_in()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00", "fr");
        var appointment = Assert.Single(await UpcomingAsync(customer));

        var result = await OnAgendaAsync(agenda => agenda.CancelByShopAsync(appointment.Id));

        Assert.Equal(new CancelResult(true), result);
        Assert.Empty(await UpcomingAsync(customer));
        var sent = mail.Sent.Last();
        Assert.Equal((AppointmentMail.CancelledByShop, "fr"), (sent.Mail, sent.Language));
        Assert.Equal(await EmailOfAsync(customer), sent.Email);
    }

    [Fact]
    public async Task The_barber_is_told_when_the_customer_could_not_be_emailed()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00");
        var appointment = Assert.Single(await UpcomingAsync(customer));
        mail.Works = false;

        var result = await OnAgendaAsync(agenda => agenda.CancelByShopAsync(appointment.Id));

        Assert.Equal(new CancelResult(true, Mailed: false), result);
    }

    // ---- The barber's day

    [Fact]
    public async Task The_day_lists_the_appointments_with_their_customers_and_the_free_times()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync("Nele Peeters");
        await BookAsync(customer, Tuesday, "09:30");

        var day = await OnAgendaAsync(agenda => agenda.GetDayAsync(Tuesday));

        Assert.True(day.HasOpeningHours);
        Assert.False(day.IsClosedByShop);
        Assert.Equal(8, day.Entries.Count);
        Assert.Equal(
            ["09:00", "09:30", "10:00"], day.Entries.Take(3).Select(entry => entry.StartsAt.ToString("HH:mm")));
        Assert.Null(day.Entries[0].Appointment);
        Assert.Equal("Nele Peeters", day.Entries[1].CustomerName);
        Assert.Equal(await EmailOfAsync(customer), day.Entries[1].CustomerEmail);
    }

    [Fact]
    public async Task Free_times_that_are_over_are_left_out_of_today()
    {
        await OpenOnAsync(DayOfWeek.Monday);
        shop.Clock.MoveTo(ShopCalendar.At(Monday, At("11:10")));

        var day = await OnAgendaAsync(agenda => agenda.GetDayAsync(Monday));

        // 11:00 is still going on, so the barber can still keep it for someone who walks in.
        Assert.Equal(["11:00", "11:30", "13:00", "13:30"], day.Entries.Select(e => e.StartsAt.ToString("HH:mm")));
    }

    [Fact]
    public async Task The_barber_keeps_a_time_for_the_shop_and_gives_it_back()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();

        Assert.True(await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("09:00"))));

        Assert.Equal(BookingStatus.NotFree, (await BookAsync(customer, Tuesday, "09:00")).Status);
        var kept = (await OnAgendaAsync(agenda => agenda.GetDayAsync(Tuesday))).Entries[0];
        Assert.Null(kept.Appointment!.CustomerId);
        // Not a second time, and not a time that is not on the list.
        Assert.False(await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("09:00"))));
        Assert.False(await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("12:00"))));

        var result = await OnAgendaAsync(agenda => agenda.CancelByShopAsync(kept.Appointment.Id));

        Assert.Equal(new CancelResult(true), result);
        Assert.Empty(mail.Sent);
        Assert.Equal(BookingStatus.Booked, (await BookAsync(customer, Tuesday, "09:00")).Status);
    }

    [Fact]
    public async Task A_closed_date_offers_nothing_but_keeps_what_was_booked()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00");

        await OnAgendaAsync(async agenda =>
        {
            await agenda.CloseDayAsync(Tuesday);
            // A second tap changes nothing.
            await agenda.CloseDayAsync(Tuesday);
            return true;
        });

        Assert.DoesNotContain(await BookableAsync(), day => day.Day == Tuesday);
        Assert.Single(await UpcomingAsync(customer));
        var day = await OnAgendaAsync(agenda => agenda.GetDayAsync(Tuesday));
        Assert.True(day.IsClosedByShop);
        Assert.Equal(customer, Assert.Single(day.Entries).Appointment!.CustomerId);

        await OnAgendaAsync(async agenda =>
        {
            await agenda.OpenDayAsync(Tuesday);
            return true;
        });

        Assert.Contains(await BookableAsync(), bookable => bookable.Day == Tuesday);
    }

    // ---- Opening hours

    [Fact]
    public async Task Saving_the_opening_hours_replaces_the_week_and_keeps_the_appointments()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:30");

        await SaveAsync(45, Hours(DayOfWeek.Wednesday, "10:00", "12:00"));

        var schedule = await OnAgendaAsync(agenda => agenda.GetScheduleAsync());
        Assert.Equal(45, schedule.Minutes);
        Assert.Equal([DayOfWeek.Wednesday], schedule.Week.Keys);
        Assert.Null(schedule.Week[DayOfWeek.Wednesday].BreakStarts);
        Assert.Equal(Tuesday, Assert.Single(await UpcomingAsync(customer)).Day);
        Assert.All(await BookableAsync(), day => Assert.Equal(DayOfWeek.Wednesday, day.Day.DayOfWeek));

        // The same day again, with other hours.
        await SaveAsync(30, Hours(DayOfWeek.Wednesday, "14:00", "16:00"));
        schedule = await OnAgendaAsync(agenda => agenda.GetScheduleAsync());
        Assert.Equal(At("14:00"), schedule.Week[DayOfWeek.Wednesday].Opens);
    }

    [Fact]
    public async Task Opening_hours_that_make_no_sense_are_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => SaveAsync(30, Hours(DayOfWeek.Monday, "18:00", "09:00")));
        await Assert.ThrowsAsync<ArgumentException>(() => SaveAsync(
            30, Hours(DayOfWeek.Monday, "09:00", "12:00"), Hours(DayOfWeek.Monday, "13:00", "18:00")));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => SaveAsync(25));

        Assert.Empty((await OnAgendaAsync(agenda => agenda.GetScheduleAsync())).Week);
    }

    // ---- What is kept

    [Fact]
    public async Task Appointments_from_more_than_a_month_ago_are_removed()
    {
        var customer = await shop.AddCustomerAsync();
        await using (var db = database.CreateContext())
        {
            db.Appointments.AddRange(Past(customer, Monday.AddDays(-31)), Past(customer, Monday.AddDays(-30)));
            await db.SaveChangesAsync();
        }

        await OnAgendaAsync(agenda => agenda.GetDayAsync(Monday));

        await using var after = database.CreateContext();
        Assert.Equal(Monday.AddDays(-30), (await after.Appointments.SingleAsync()).Day);
    }

    [Fact]
    public async Task Deleting_a_customer_removes_their_appointments_and_frees_the_times()
    {
        await OpenOnAsync(DayOfWeek.Tuesday);
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, Tuesday, "09:00");

        await using (var db = database.CreateContext())
        {
            db.Users.Remove(await db.Users.SingleAsync(user => user.Id == customer));
            await db.SaveChangesAsync();
        }

        await using var after = database.CreateContext();
        Assert.Empty(await after.Appointments.ToListAsync());
        Assert.Contains(At("09:00"), (await BookableAsync())[0].Times);
    }

    // ---- Helpers

    private static TimeOnly At(string time) => TimeOnly.ParseExact(time, "HH:mm");

    private static OpeningHours Hours(DayOfWeek day, string opens, string closes) =>
        new() { Day = day, Opens = At(opens), Closes = At(closes) };

    // Open from 09:00 to 14:00 with a break from 12:00 to 13:00, appointments of half an hour.
    private Task OpenOnAsync(DayOfWeek day) => SaveAsync(
        30, new OpeningHours
        {
            Day = day,
            Opens = At("09:00"),
            Closes = At("14:00"),
            BreakStarts = At("12:00"),
            BreakEnds = At("13:00"),
        });

    private Task SaveAsync(int minutes, params OpeningHours[] week) => OnAgendaAsync(async agenda =>
    {
        await agenda.SaveScheduleAsync(minutes, week);
        return true;
    });

    // One "request": a fresh database context, like in the app.
    private async Task<T> OnAgendaAsync<T>(Func<BookingService, Task<T>> action, params IInterceptor[] interceptors)
    {
        var current = DatabaseFixture.InShop(shop.Id);
        await using var db = database.CreateContext(current, interceptors);
        return await action(new BookingService(db, current, shop.Clock, mail, NullLogger<BookingService>.Instance));
    }

    private Task<IReadOnlyList<BookableDay>> BookableAsync() => OnAgendaAsync(agenda => agenda.GetBookableDaysAsync());

    private Task<IReadOnlyList<Appointment>> UpcomingAsync(string customer) =>
        OnAgendaAsync(agenda => agenda.GetUpcomingAsync(customer));

    private Task<BookingResult> BookAsync(
        string customer, DateOnly day, string time, string language = "en", params IInterceptor[] interceptors) =>
        OnAgendaAsync(agenda => agenda.BookAsync(customer, day, At(time), language), interceptors);

    private Task<BookingResult> PrivateVisitAsync(string customer, DateOnly day, string time, string address) =>
        OnAgendaAsync(agenda => agenda.BookAsync(customer, day, At(time), "en", address));

    private Task<CancelResult> CancelAsync(string customer, int id) =>
        OnAgendaAsync(agenda => agenda.CancelAsync(customer, id));

    private async Task<string> EmailOfAsync(string customer)
    {
        await using var db = database.CreateContext();
        return (await db.Users.SingleAsync(user => user.Id == customer)).Email!;
    }

    private static Appointment Past(string customer, DateOnly day) => new()
    {
        ShopId = Shop.FirstId,
        CustomerId = customer,
        Day = day,
        StartsAt = At("09:00"),
        EndsAt = At("09:30"),
        CreatedAt = ShopCalendar.At(day, At("09:00")),
    };

    // Does something else just before the intercepted context saves.
    private sealed class BeforeSaving(Func<Task> action) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await action();
            return result;
        }
    }
}
