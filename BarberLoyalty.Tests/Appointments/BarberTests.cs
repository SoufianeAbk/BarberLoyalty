using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests.Appointments;

// A shop with several barbers: each has an agenda of their own, with their own days off. Against
// a real database of its own, like the booking tests.
public class BarberTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    // The clock starts on Monday 15 June 2026 at 10:00 in Brussels. The shop is open on Tuesdays
    // and Wednesdays from 09:00 to 11:00, with appointments of half an hour.
    private static readonly DateOnly Monday = new(2026, 6, 15);
    private static readonly DateOnly Tuesday = Monday.AddDays(1);
    private static readonly DateOnly Wednesday = Monday.AddDays(2);
    private static readonly string[] WholeMorning = ["09:00", "09:30", "10:00", "10:30"];

    private readonly TestShop shop = new(database);
    private readonly RecordingMailer mail = new();

    public async Task InitializeAsync()
    {
        await using (var db = database.CreateContext())
        {
            await db.Appointments.ExecuteDeleteAsync();
            await db.BarberLeaves.ExecuteDeleteAsync();
            await db.Barbers.ExecuteDeleteAsync();
            await db.ClosedDays.ExecuteDeleteAsync();
            await db.OpeningHours.ExecuteDeleteAsync();
            await db.BookingSettings.ExecuteDeleteAsync();
        }

        await OpenAsync(shop);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ---- Booking

    [Fact]
    public async Task Two_barbers_can_each_take_a_customer_at_the_same_time_and_no_more()
    {
        await AddBarberAsync("Amir");
        await AddBarberAsync("Bo");
        var first = await shop.AddCustomerAsync();
        var second = await shop.AddCustomerAsync();
        var third = await shop.AddCustomerAsync();

        Assert.Equal(BookingStatus.Booked, (await BookAsync(first, "09:00")).Status);
        Assert.Contains("09:00", await TimesAsync());
        Assert.Equal(BookingStatus.Booked, (await BookAsync(second, "09:00")).Status);

        Assert.DoesNotContain("09:00", await TimesAsync());
        Assert.Equal(BookingStatus.NotFree, (await BookAsync(third, "09:00")).Status);
        Assert.NotEqual((await AppointmentOfAsync(first)).BarberId, (await AppointmentOfAsync(second)).BarberId);
    }

    [Fact]
    public async Task A_customer_who_chooses_a_barber_gets_that_one_and_sees_only_their_free_times()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");
        var first = await shop.AddCustomerAsync();
        var second = await shop.AddCustomerAsync();

        await BookAsync(first, "09:00", bo);

        Assert.Equal(bo, (await AppointmentOfAsync(first)).BarberId);
        Assert.DoesNotContain("09:00", await TimesAsync(bo));
        Assert.Equal(WholeMorning, await TimesAsync(amir));
        // Bo is taken then, even though Amir is not.
        Assert.Equal(BookingStatus.NotFree, (await BookAsync(second, "09:00", bo)).Status);
        Assert.Equal(BookingStatus.Booked, (await BookAsync(second, "09:00", amir)).Status);
        // The confirmations say who it is with.
        Assert.Equal(["Bo", "Amir"], mail.Sent.Select(sent => sent.Barber));
    }

    [Fact]
    public async Task With_no_preference_a_customer_gets_the_barber_with_the_least_to_do_that_day()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");
        var regular = await shop.AddCustomerAsync();
        var anyone = await shop.AddCustomerAsync();
        await BookAsync(regular, "09:00", amir);

        await BookAsync(anyone, "10:00");

        Assert.Equal(bo, (await AppointmentOfAsync(anyone)).BarberId);
    }

    [Fact]
    public async Task A_customer_cannot_have_the_same_time_with_two_barbers()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, "09:00", amir);

        var again = await BookAsync(customer, "09:00", bo);

        Assert.Equal(BookingStatus.AlreadyYours, again.Status);
        Assert.Equal(amir, (await AppointmentOfAsync(customer)).BarberId);
        Assert.Single(mail.Sent);
    }

    [Fact]
    public async Task The_choice_of_a_barber_says_how_soon_each_has_time()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");
        var cem = await AddBarberAsync("Cem");
        var dario = await AddBarberAsync("Dario");
        await BookAsync(await shop.AddCustomerAsync(), "09:00", bo);
        await OnBarbersAsync(barbers => barbers.UpdateAsync(cem, "Cem", [DayOfWeek.Tuesday]));
        await OnBarbersAsync(barbers => barbers.UpdateAsync(dario, "Dario", [DayOfWeek.Tuesday, DayOfWeek.Wednesday]));

        var first = await OnAgendaAsync(agenda => agenda.GetFirstFreeTimesAsync());

        Assert.Equal(new FirstFreeTime(Tuesday, At("09:00")), first[amir]);
        Assert.Equal(new FirstFreeTime(Tuesday, At("09:30")), first[bo]);
        Assert.Equal(new FirstFreeTime(Wednesday, At("09:00")), first[cem]);
        // Never there on the days the shop is open.
        Assert.DoesNotContain(dario, first.Keys);
    }

    // Someone else takes the first barber between the checks and the save, which two bookings at
    // the same time only do by chance. The other barber is still free.
    [Fact]
    public async Task When_a_barber_is_taken_during_the_booking_the_customer_gets_another_one()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");
        var slow = await shop.AddCustomerAsync();
        var fast = await shop.AddCustomerAsync();

        var result = await OnAgendaAsync(
            agenda => agenda.BookAsync(slow, Tuesday, At("09:00"), "en"),
            shop,
            new OnceBeforeSaving(() => BookAsync(fast, "09:00", amir)));

        Assert.Equal(BookingStatus.Booked, result.Status);
        Assert.Equal(bo, (await AppointmentOfAsync(slow)).BarberId);
        Assert.Equal(amir, (await AppointmentOfAsync(fast)).BarberId);
    }

    // ---- Days off and holidays

    [Fact]
    public async Task A_barber_is_not_offered_on_their_days_off_or_during_their_holidays()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");
        var customer = await shop.AddCustomerAsync();
        var nextTuesday = Tuesday.AddDays(7);

        // Amir never works on Tuesdays. Bo is away from this Wednesday up to next Tuesday.
        await OnBarbersAsync(barbers => barbers.UpdateAsync(amir, "Amir", [DayOfWeek.Tuesday]));
        await OnBarbersAsync(barbers => barbers.AddLeaveAsync(bo, Wednesday, nextTuesday));

        Assert.Equal(
            [Wednesday, Wednesday.AddDays(7), Wednesday.AddDays(14), Wednesday.AddDays(21)],
            await DaysAsync(amir));
        Assert.Equal(
            [Tuesday, Wednesday.AddDays(7), Tuesday.AddDays(14), Wednesday.AddDays(14), Tuesday.AddDays(21), Wednesday.AddDays(21)],
            await DaysAsync(bo));
        // Next Tuesday nobody is there, so the day is not offered at all.
        Assert.DoesNotContain(nextTuesday, await DaysAsync());
        Assert.Equal(BookingStatus.NotFree, (await BookAsync(customer, "09:00", day: nextTuesday)).Status);
        Assert.Equal(BookingStatus.NotFree, (await BookAsync(customer, "09:00", amir)).Status);
        // With no preference you get whoever is there.
        Assert.Equal(BookingStatus.Booked, (await BookAsync(customer, "09:00")).Status);
        Assert.Equal(bo, (await AppointmentOfAsync(customer)).BarberId);
    }

    [Fact]
    public async Task A_holiday_has_to_be_still_to_come_and_within_a_year()
    {
        var amir = await AddBarberAsync("Amir");
        Task<LeaveResult> Away(DateOnly first, DateOnly last) =>
            OnBarbersAsync(barbers => barbers.AddLeaveAsync(amir, first, last));

        Assert.Equal(LeaveResult.BadDates, await Away(Wednesday, Tuesday));
        Assert.Equal(LeaveResult.BadDates, await Away(Monday.AddDays(-7), Monday.AddDays(-1)));
        Assert.Equal(LeaveResult.BadDates, await Away(Monday, Monday.AddYears(1).AddDays(1)));
        // One that ends today is fine, and a second tap does not add it twice.
        Assert.Equal(LeaveResult.Added, await Away(Monday.AddDays(-7), Monday));
        Assert.Equal(LeaveResult.Added, await Away(Monday.AddDays(-7), Monday));
        Assert.Single(await OnBarbersAsync(barbers => barbers.GetLeaveAsync(amir)));

        // Once it is over it is no longer listed.
        shop.Clock.MoveTo(ShopCalendar.At(Tuesday, At("09:00")));
        Assert.Empty(await OnBarbersAsync(barbers => barbers.GetLeaveAsync(amir)));
    }

    [Fact]
    public async Task The_shop_hears_how_many_customers_booked_a_day_their_barber_turns_out_to_be_away()
    {
        var amir = await AddBarberAsync("Amir");
        var first = await shop.AddCustomerAsync();
        var second = await shop.AddCustomerAsync();
        await BookAsync(first, "09:00", amir, Tuesday);
        await BookAsync(second, "09:00", amir, Wednesday);
        // A time the shop blocked itself has nobody to tell.
        await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("10:00"), amir));
        Task<int> Waiting() => OnBarbersAsync(barbers => barbers.CountAppointmentsWhileAwayAsync(amir));
        Assert.Equal(0, await Waiting());

        await OnBarbersAsync(barbers => barbers.AddLeaveAsync(amir, Tuesday, Tuesday));
        Assert.Equal(1, await Waiting());
        await OnBarbersAsync(barbers => barbers.UpdateAsync(amir, "Amir", [DayOfWeek.Wednesday]));
        Assert.Equal(2, await Waiting());

        // The appointments stay until the shop cancels them.
        await AppointmentOfAsync(first);
        await AppointmentOfAsync(second);
    }

    // ---- The barbers' agenda

    [Fact]
    public async Task The_agenda_of_a_day_has_the_times_of_each_barber_and_says_who_is_away()
    {
        var bo = await AddBarberAsync("Bo");
        var amir = await AddBarberAsync("Amir");
        var chris = await AddBarberAsync("Chris");
        await OnBarbersAsync(barbers => barbers.UpdateAsync(chris, "Chris", [DayOfWeek.Tuesday]));
        var customer = await shop.AddCustomerAsync("Nele Peeters");
        await BookAsync(customer, "09:00", bo);

        var day = await OnAgendaAsync(agenda => agenda.GetDayAsync(Tuesday));

        Assert.Equal(
            [new AgendaBarber(amir, "Amir", false), new AgendaBarber(bo, "Bo", false), new AgendaBarber(chris, "Chris", true)],
            day.Barbers);
        Assert.Equal(4, day.Entries.Count(entry => entry.BarberId == amir && entry.Appointment is null));
        Assert.Equal(3, day.Entries.Count(entry => entry.BarberId == bo && entry.Appointment is null));
        var booked = Assert.Single(day.Entries, entry => entry.Appointment is not null);
        Assert.Equal("Bo", booked.BarberName);
        Assert.Equal("Nele Peeters", booked.CustomerName);
        Assert.DoesNotContain(day.Entries, entry => entry.BarberId == chris);
    }

    [Fact]
    public async Task A_time_is_blocked_for_one_barber_only()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");

        Assert.True(await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("09:00"), amir)));

        Assert.False(await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("09:00"), amir)));
        // The shop has no agenda of its own any more, only those of its barbers.
        Assert.False(await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("09:00"))));
        Assert.Equal(["09:30", "10:00", "10:30"], await TimesAsync(amir));
        Assert.Equal(WholeMorning, await TimesAsync(bo));
    }

    // ---- Adding and removing barbers

    [Fact]
    public async Task The_first_barber_takes_over_the_agenda_the_shop_already_had()
    {
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, "09:00");
        await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("10:00")));
        // What another shop has stays as it is.
        var other = await shop.AnotherShopAsync();
        await OpenAsync(other);
        var theirs = await other.AddCustomerAsync();
        await OnAgendaAsync(agenda => agenda.BookAsync(theirs, Tuesday, At("09:00"), "en"), other);

        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");

        Assert.Equal([amir, amir], (await AllAppointmentsAsync(shop)).Select(a => a.BarberId!.Value));
        Assert.Null(Assert.Single(await AllAppointmentsAsync(other)).BarberId);
        Assert.Equal(["09:30", "10:30"], await TimesAsync(amir));
        Assert.Equal(WholeMorning, await TimesAsync(bo));
    }

    [Fact]
    public async Task A_barber_needs_a_name_which_is_tidied_up_and_used_once_in_a_shop()
    {
        Task<BarberResult> Add(string name) => OnBarbersAsync(barbers => barbers.AddAsync(name));

        Assert.Equal(BarberResult.BadName, await Add("   "));
        Assert.Equal(BarberResult.BadName, await Add(new string('a', Barber.MaxNameLength + 1)));
        Assert.Equal(BarberResult.Saved, await Add("  Amir   El  Amrani "));
        Assert.Equal(BarberResult.NameTaken, await Add("Amir El Amrani"));
        var bo = await AddBarberAsync("Bo");
        Assert.Equal(
            BarberResult.NameTaken, await OnBarbersAsync(barbers => barbers.UpdateAsync(bo, "Amir El Amrani", [])));
        Assert.Equal(BarberResult.BadName, await OnBarbersAsync(barbers => barbers.UpdateAsync(bo, "", [])));

        Assert.Equal(
            ["Amir El Amrani", "Bo"],
            (await OnBarbersAsync(barbers => barbers.ListAsync())).Select(barber => barber.Name));
        // Another shop can have an Amir of its own.
        var other = await shop.AnotherShopAsync();
        Assert.Equal(BarberResult.Saved, await OnBarbersAsync(barbers => barbers.AddAsync("Amir El Amrani"), other));
    }

    [Fact]
    public async Task A_barber_with_a_customer_still_to_come_cannot_be_removed()
    {
        var amir = await AddBarberAsync("Amir");
        await AddBarberAsync("Bo");
        var customer = await shop.AddCustomerAsync();
        await BookAsync(customer, "09:00", amir);
        await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("10:00"), amir));
        await OnBarbersAsync(barbers => barbers.AddLeaveAsync(amir, Wednesday, Wednesday));

        Assert.Equal(RemoveBarberResult.HasAppointments, await OnBarbersAsync(barbers => barbers.RemoveAsync(amir)));
        Assert.Equal(2, (await AllAppointmentsAsync(shop)).Count);

        var appointment = await AppointmentOfAsync(customer);
        await OnAgendaAsync(agenda => agenda.CancelByShopAsync(appointment.Id));
        Assert.Equal(RemoveBarberResult.Removed, await OnBarbersAsync(barbers => barbers.RemoveAsync(amir)));

        // The time the shop had blocked and the holiday went with them.
        Assert.Equal("Bo", Assert.Single(await OnBarbersAsync(barbers => barbers.ListAsync())).Name);
        Assert.Empty(await AllAppointmentsAsync(shop));
        await using var db = shop.Open(out _);
        Assert.Empty(await db.BarberLeaves.ToListAsync());
    }

    [Fact]
    public async Task Appointments_that_are_over_do_not_keep_a_barber()
    {
        var amir = await AddBarberAsync("Amir");
        await BookAsync(await shop.AddCustomerAsync(), "09:00", amir);

        shop.Clock.MoveTo(ShopCalendar.At(Wednesday, At("09:00")));

        Assert.Equal(RemoveBarberResult.Removed, await OnBarbersAsync(barbers => barbers.RemoveAsync(amir)));
        Assert.Empty(await AllAppointmentsAsync(shop));
    }

    // ---- Shops

    [Fact]
    public async Task Another_shop_cannot_see_change_or_book_the_barbers_of_this_one()
    {
        var amir = await AddBarberAsync("Amir");
        await AddBarberAsync("Bo");
        await OnBarbersAsync(barbers => barbers.AddLeaveAsync(amir, Wednesday, Wednesday));
        var leave = Assert.Single(await OnBarbersAsync(barbers => barbers.GetLeaveAsync(amir)));
        var other = await shop.AnotherShopAsync();
        await OpenAsync(other);
        var theirs = await other.AddCustomerAsync();

        Assert.Empty(await OnBarbersAsync(barbers => barbers.ListAsync(), other));
        Assert.Null(await OnBarbersAsync(barbers => barbers.FindAsync(amir), other));
        Assert.Empty(await OnBarbersAsync(barbers => barbers.GetLeaveAsync(amir), other));
        Assert.Equal(
            BarberResult.NotFound, await OnBarbersAsync(barbers => barbers.UpdateAsync(amir, "Ours now", []), other));
        Assert.Equal(
            LeaveResult.NotFound,
            await OnBarbersAsync(barbers => barbers.AddLeaveAsync(amir, Tuesday, Tuesday), other));
        Assert.False(await OnBarbersAsync(barbers => barbers.RemoveLeaveAsync(amir, leave.Id), other));
        Assert.Equal(RemoveBarberResult.NotFound, await OnBarbersAsync(barbers => barbers.RemoveAsync(amir), other));
        // Their agenda knows nothing of these barbers.
        Assert.Empty((await OnAgendaAsync(agenda => agenda.GetDayAsync(Tuesday), other)).Barbers);
        Assert.Empty(await OnAgendaAsync(agenda => agenda.GetBookableDaysAsync(amir), other));
        Assert.Empty(await OnAgendaAsync(agenda => agenda.GetFirstFreeTimesAsync(), other));
        Assert.False(await OnAgendaAsync(agenda => agenda.KeepAsync(Tuesday, At("09:00"), amir), other));
        var booking = await OnAgendaAsync(
            agenda => agenda.BookAsync(theirs, Tuesday, At("09:00"), "en", barberId: amir), other);
        Assert.Equal(BookingStatus.NotFree, booking.Status);

        // And here nothing changed.
        Assert.Equal(
            ["Amir", "Bo"], (await OnBarbersAsync(barbers => barbers.ListAsync())).Select(barber => barber.Name));
        Assert.Single(await OnBarbersAsync(barbers => barbers.GetLeaveAsync(amir)));
    }

    [Fact]
    public async Task The_first_free_times_are_those_of_the_barbers_of_that_shop_only()
    {
        var amir = await AddBarberAsync("Amir");
        await BookAsync(await shop.AddCustomerAsync(), "09:00", amir);
        var other = await shop.AnotherShopAsync();
        await OpenAsync(other);
        await OnBarbersAsync(barbers => barbers.AddAsync("Dana"), other);
        var dana = Assert.Single(await OnBarbersAsync(barbers => barbers.ListAsync(), other)).Id;

        var ours = await OnAgendaAsync(agenda => agenda.GetFirstFreeTimesAsync());
        var theirs = await OnAgendaAsync(agenda => agenda.GetFirstFreeTimesAsync(), other);

        Assert.Equal((amir, new FirstFreeTime(Tuesday, At("09:30"))), Only(ours));
        Assert.Equal((dana, new FirstFreeTime(Tuesday, At("09:00"))), Only(theirs));

        // A shop that is switched off has nothing to choose.
        await using (var db = other.Open(out _))
        {
            await db.Shops.Where(row => row.Id == other.Id).ExecuteUpdateAsync(
                row => row.SetProperty(one => one.DisabledAt, other.Clock.GetUtcNow()));
        }

        Assert.Empty(await OnAgendaAsync(agenda => agenda.GetFirstFreeTimesAsync(), other));

        static (int, FirstFreeTime) Only(IReadOnlyDictionary<int, FirstFreeTime> times)
        {
            var (barber, time) = Assert.Single(times);
            return (barber, time);
        }
    }

    // What the app checks, the database enforces too.
    [Fact]
    public async Task The_database_gives_a_barber_one_customer_at_a_time()
    {
        var amir = await AddBarberAsync("Amir");
        var bo = await AddBarberAsync("Bo");
        var first = await shop.AddCustomerAsync();
        var second = await shop.AddCustomerAsync();
        await StoreAsync(shop, first, amir);

        // The same barber at the same time, and the same customer with another barber.
        await Assert.ThrowsAsync<DbUpdateException>(() => StoreAsync(shop, second, amir));
        await Assert.ThrowsAsync<DbUpdateException>(() => StoreAsync(shop, first, bo));
        await StoreAsync(shop, second, bo);

        // And no appointment can be with a barber of another shop.
        var other = await shop.AnotherShopAsync();
        var theirs = await other.AddCustomerAsync();
        await Assert.ThrowsAsync<DbUpdateException>(() => StoreAsync(other, theirs, amir));
    }

    // ---- Helpers

    private static TimeOnly At(string time) => TimeOnly.ParseExact(time, "HH:mm");

    private Task OpenAsync(TestShop at) => OnAgendaAsync(
        async agenda =>
        {
            await agenda.SaveScheduleAsync(
                30,
                [
                    new OpeningHours { Day = DayOfWeek.Tuesday, Opens = At("09:00"), Closes = At("11:00") },
                    new OpeningHours { Day = DayOfWeek.Wednesday, Opens = At("09:00"), Closes = At("11:00") },
                ]);
            return true;
        },
        at);

    // One "request" about this shop, or about another one: a fresh database context, like in the app.
    private async Task<T> OnAgendaAsync<T>(
        Func<BookingService, Task<T>> action, TestShop? at = null, params IInterceptor[] interceptors)
    {
        var current = DatabaseFixture.InShop((at ?? shop).Id);
        await using var db = database.CreateContext(current, interceptors);
        return await action(new BookingService(db, current, shop.Clock, mail, NullLogger<BookingService>.Instance));
    }

    private async Task<T> OnBarbersAsync<T>(Func<BarberService, Task<T>> action, TestShop? at = null)
    {
        var current = DatabaseFixture.InShop((at ?? shop).Id);
        await using var db = database.CreateContext(current);
        return await action(new BarberService(db, current, shop.Clock));
    }

    private async Task<int> AddBarberAsync(string name)
    {
        Assert.Equal(BarberResult.Saved, await OnBarbersAsync(barbers => barbers.AddAsync(name)));
        return (await OnBarbersAsync(barbers => barbers.ListAsync())).Single(barber => barber.Name == name).Id;
    }

    // On the first Tuesday unless another day is given, and with any barber unless one is.
    private Task<BookingResult> BookAsync(string customer, string time, int? barber = null, DateOnly? day = null) =>
        OnAgendaAsync(agenda => agenda.BookAsync(customer, day ?? Tuesday, At(time), "en", barberId: barber));

    // The days a customer can choose, with this barber or with any.
    private async Task<List<DateOnly>> DaysAsync(int? barber = null) =>
        (await OnAgendaAsync(agenda => agenda.GetBookableDaysAsync(barber))).Select(day => day.Day).ToList();

    // The free times of the first Tuesday, with this barber or with any.
    private async Task<List<string>> TimesAsync(int? barber = null) =>
        (await OnAgendaAsync(agenda => agenda.GetBookableDaysAsync(barber)))
            .Where(day => day.Day == Tuesday)
            .SelectMany(day => day.Times)
            .Select(time => time.ToString("HH:mm"))
            .ToList();

    private async Task<Appointment> AppointmentOfAsync(string customer) =>
        Assert.Single(await OnAgendaAsync(agenda => agenda.GetUpcomingAsync(customer)));

    private static async Task<List<Appointment>> AllAppointmentsAsync(TestShop at)
    {
        await using var db = at.Open(out _);
        return await db.Appointments.AsNoTracking().OrderBy(a => a.StartsAt).ToListAsync();
    }

    // Straight into the database, past everything the app checks first.
    private static async Task StoreAsync(TestShop at, string customer, int barber)
    {
        await using var db = at.Open(out _);
        db.Appointments.Add(new Appointment
        {
            ShopId = at.Id,
            BarberId = barber,
            CustomerId = customer,
            Day = Tuesday,
            StartsAt = At("09:00"),
            EndsAt = At("09:30"),
            CreatedAt = at.Clock.GetUtcNow(),
        });
        await db.SaveChangesAsync();
    }

    // Does something else just before the first time the intercepted context saves.
    private sealed class OnceBeforeSaving(Func<Task> action) : SaveChangesInterceptor
    {
        private bool done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!done)
            {
                done = true;
                await action();
            }

            return result;
        }
    }
}
