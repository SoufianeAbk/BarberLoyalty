using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public enum BookingStatus
{
    Booked,

    // This customer already has this time, for example after pressing the button twice.
    AlreadyYours,
    NotFree,
    TooMany,

    // A private visit without an address, or with one that is too long.
    BadAddress,

    // The platform has switched the shop off.
    ShopDisabled,
}

// Mailed is false when the confirmation could not be sent. The booking stands either way.
public sealed record BookingResult(BookingStatus Status, bool Mailed = true);

// Cancelled is false when there was nothing (left) to cancel. Mailed is false when a customer
// should have had an email about it and it could not be sent.
public sealed record CancelResult(bool Cancelled, bool Mailed = true);

// How long an appointment takes and the hours per day of the week. A day without hours is closed.
public sealed record Schedule(int Minutes, IReadOnlyDictionary<DayOfWeek, OpeningHours> Week);

public sealed record BookableDay(DateOnly Day, IReadOnlyList<TimeOnly> Times);

// The first time a customer can still choose with a barber.
public sealed record FirstFreeTime(DateOnly Day, TimeOnly Time);

// One line of a day in the agenda: a free time (no appointment), a time the shop keeps for itself
// (an appointment without a customer), or the appointment of a customer. BarberId says whose it
// is; in a shop without barbers it is null.
public sealed record AgendaEntry(
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    Appointment? Appointment,
    string? CustomerName,
    string? CustomerEmail,
    bool IsOver,
    int? BarberId = null,
    string? BarberName = null);

// A barber as a day of the agenda shows them. Away is on one of their days off or on holiday.
public sealed record AgendaBarber(int Id, string Name, bool IsAway);

public sealed record AgendaDay(
    DateOnly Day,
    bool IsClosedByShop,
    bool HasOpeningHours,
    IReadOnlyList<AgendaEntry> Entries,
    IReadOnlyList<AgendaBarber> Barbers);

// Booking and cancelling in the agenda of the current shop, for its customers and for whoever
// runs it. Each barber of the shop has an agenda of their own; a shop that lists none has one.
// The server decides which times are free; what a request asks for is only a choice among them.
public sealed class BookingService(
    ApplicationDbContext db,
    ICurrentShop currentShop,
    TimeProvider clock,
    IAppointmentMailer mailer,
    ILogger<BookingService> logger)
{
    // Appointments from longer ago than this are removed (see the privacy policy).
    public const int KeepDays = 30;

    public async Task<Schedule> GetScheduleAsync(CancellationToken cancellationToken = default)
    {
        var settings = await db.BookingSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var week = await db.OpeningHours.AsNoTracking().ToDictionaryAsync(hours => hours.Day, cancellationToken);
        return new Schedule(settings?.AppointmentMinutes ?? Agenda.DefaultLength, week);
    }

    // Replaces the opening hours: a day that is not given is closed. Appointments that are
    // already booked stay as they are.
    public async Task SaveScheduleAsync(
        int minutes, IReadOnlyCollection<OpeningHours> week, CancellationToken cancellationToken = default)
    {
        if (!Agenda.Lengths.Contains(minutes))
        {
            throw new ArgumentOutOfRangeException(nameof(minutes), minutes, "Not a length that can be chosen.");
        }

        if (!week.All(Agenda.IsValid) || week.DistinctBy(hours => hours.Day).Count() != week.Count)
        {
            throw new ArgumentException("These opening hours do not make sense.", nameof(week));
        }

        var shopId = currentShop.Require();
        var settings = await db.BookingSettings.SingleOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new BookingSettings { ShopId = shopId };
            db.BookingSettings.Add(settings);
        }

        settings.AppointmentMinutes = minutes;

        var stored = await db.OpeningHours.ToDictionaryAsync(hours => hours.Day, cancellationToken);
        foreach (var hours in week)
        {
            hours.ShopId = shopId;
            if (stored.Remove(hours.Day, out var existing))
            {
                db.Entry(existing).CurrentValues.SetValues(hours);
            }
            else
            {
                db.OpeningHours.Add(hours);
            }
        }

        db.OpeningHours.RemoveRange(stored.Values);
        await db.SaveChangesAsync(cancellationToken);
    }

    // ---- Customers

    // The days a customer can still choose, with their free times: with the barber they ask for,
    // or with any. None while the shop is switched off.
    public async Task<IReadOnlyList<BookableDay>> GetBookableDaysAsync(
        int? barberId = null, CancellationToken cancellationToken = default)
    {
        if (await IsDisabledAsync(cancellationToken))
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var today = ShopCalendar.DayOf(now);
        var openings = await GetOpeningsAsync(
            await GetScheduleAsync(cancellationToken), today, today.AddDays(Agenda.DaysAhead), cancellationToken);

        var days = new List<BookableDay>();
        for (var day = today; day <= today.AddDays(Agenda.DaysAhead); day = day.AddDays(1))
        {
            var times = openings.FreeOn(day, barberId, now)
                .SelectMany(agenda => agenda.Times)
                .Distinct()
                .Order()
                .ToList();
            if (times.Count > 0)
            {
                days.Add(new BookableDay(day, times));
            }
        }

        return days;
    }

    // For each barber of the shop the first time a customer can still choose, so that the choice of
    // a barber can say how soon that is. A barber without any is left out. None while the shop is
    // switched off.
    public async Task<IReadOnlyDictionary<int, FirstFreeTime>> GetFirstFreeTimesAsync(
        CancellationToken cancellationToken = default)
    {
        var first = new Dictionary<int, FirstFreeTime>();
        if (await IsDisabledAsync(cancellationToken))
        {
            return first;
        }

        var now = clock.GetUtcNow();
        var today = ShopCalendar.DayOf(now);
        var openings = await GetOpeningsAsync(
            await GetScheduleAsync(cancellationToken), today, today.AddDays(Agenda.DaysAhead), cancellationToken);

        for (var day = today; day <= today.AddDays(Agenda.DaysAhead); day = day.AddDays(1))
        {
            foreach (var (barberId, times) in openings.FreeOn(day, barberId: null, now))
            {
                if (barberId is { } id && times.Count > 0)
                {
                    first.TryAdd(id, new FirstFreeTime(day, times[0]));
                }
            }

            if (first.Count == openings.Barbers.Count)
            {
                break;
            }
        }

        return first;
    }

    // A customer's appointments that are not over yet, the first one first.
    public async Task<IReadOnlyList<Appointment>> GetUpcomingAsync(
        string customerId, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = ShopCalendar.DayOf(now);
        var appointments = await db.Appointments.AsNoTracking()
            .Where(appointment => appointment.CustomerId == customerId && appointment.Day >= today)
            .OrderBy(appointment => appointment.Day)
            .ThenBy(appointment => appointment.StartsAt)
            .ToListAsync(cancellationToken);

        return appointments
            .Where(appointment => ShopCalendar.At(appointment.Day, appointment.EndsAt) > now)
            .ToList();
    }

    // homeAddress is given for a private visit, where the barber goes to the customer. It is
    // checked here whatever the page did, and a visit that is not private gets none. Without a
    // barberId the customer gets whoever is free, the quietest one of that day first.
    public async Task<BookingResult> BookAsync(
        string customerId,
        DateOnly day,
        TimeOnly start,
        string language,
        string? homeAddress = null,
        int? barberId = null,
        CancellationToken cancellationToken = default)
    {
        if (await IsDisabledAsync(cancellationToken))
        {
            return new BookingResult(BookingStatus.ShopDisabled);
        }

        var address = HomeAddress.Clean(homeAddress);
        if (homeAddress is not null && address is null)
        {
            return new BookingResult(BookingStatus.BadAddress);
        }

        var now = clock.GetUtcNow();
        var upcoming = await GetUpcomingAsync(customerId, cancellationToken);
        if (upcoming.Any(appointment => appointment.Day == day && appointment.StartsAt == start))
        {
            return new BookingResult(BookingStatus.AlreadyYours);
        }

        if (upcoming.Count(appointment => ShopCalendar.At(appointment.Day, appointment.StartsAt) > now)
            >= Agenda.MaxUpcoming)
        {
            return new BookingResult(BookingStatus.TooMany);
        }

        var today = ShopCalendar.DayOf(now);
        if (day < today || day > today.AddDays(Agenda.DaysAhead))
        {
            return new BookingResult(BookingStatus.NotFree);
        }

        var schedule = await GetScheduleAsync(cancellationToken);
        var openings = await GetOpeningsAsync(schedule, day, day, cancellationToken);
        var free = openings.FreeOn(day, barberId, now)
            .Where(agenda => agenda.Times.Contains(start))
            .OrderBy(agenda => openings.Booked(day, agenda.BarberId))
            .ThenBy(agenda => agenda.BarberId)
            .Select(agenda => agenda.BarberId)
            .ToList();

        // The next one, when someone else takes an agenda while this runs.
        foreach (var chosen in free)
        {
            var appointment = new Appointment
            {
                ShopId = currentShop.Require(),
                BarberId = chosen,
                CustomerId = customerId,
                Day = day,
                StartsAt = start,
                EndsAt = start.AddMinutes(schedule.Minutes),
                CreatedAt = now,
                Language = language,
                HomeAddress = address,
            };
            if (await TryAddAsync(appointment, cancellationToken))
            {
                await RemoveOldAsync(today, cancellationToken);
                return new BookingResult(BookingStatus.Booked, await TellAsync(appointment, AppointmentMail.Booked));
            }

            // Taken in the meantime, by a second tap of this customer.
            if (await db.Appointments.AnyAsync(
                    a => a.Day == day && a.StartsAt == start && a.CustomerId == customerId, cancellationToken))
            {
                return new BookingResult(BookingStatus.AlreadyYours);
            }
        }

        return new BookingResult(BookingStatus.NotFree);
    }

    // A customer cancels their own appointment, up to the moment it starts.
    public async Task<CancelResult> CancelAsync(
        string customerId, int id, CancellationToken cancellationToken = default)
    {
        var appointment = await db.Appointments.SingleOrDefaultAsync(
            a => a.Id == id && a.CustomerId == customerId, cancellationToken);
        if (appointment is null
            || ShopCalendar.At(appointment.Day, appointment.StartsAt) <= clock.GetUtcNow()
            || !await TryRemoveAsync(appointment, cancellationToken))
        {
            return new CancelResult(false);
        }

        return new CancelResult(true, await TellAsync(appointment, AppointmentMail.CancelledByCustomer));
    }

    // ---- The barber

    // One day as the barber sees it, in order of time.
    public async Task<AgendaDay> GetDayAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        await RemoveOldAsync(ShopCalendar.DayOf(now), cancellationToken);

        var schedule = await GetScheduleAsync(cancellationToken);
        var openings = await GetOpeningsAsync(schedule, day, day, cancellationToken);
        var team = openings.Barbers
            .Select(barber => new AgendaBarber(barber.Id, barber.Name, !openings.IsWorking(barber, day)))
            .ToList();
        var names = team.ToDictionary(barber => barber.Id, barber => barber.Name);
        var booked = await (
            from appointment in db.Appointments.AsNoTracking()
            where appointment.Day == day
            join user in db.Users on appointment.CustomerId equals user.Id into users
            from user in users.DefaultIfEmpty()
            select new
            {
                Appointment = appointment,
                Name = user == null ? null : user.Name,
                Email = user == null ? null : user.Email,
            }).ToListAsync(cancellationToken);

        var entries = booked
            .Select(row => new AgendaEntry(
                row.Appointment.StartsAt,
                row.Appointment.EndsAt,
                row.Appointment,
                row.Name,
                row.Email,
                ShopCalendar.At(day, row.Appointment.EndsAt) <= now,
                row.Appointment.BarberId,
                NameOf(names, row.Appointment.BarberId)))
            .ToList();

        // Free times that are over are of no use to anyone, so they are left out.
        foreach (var (barberId, times) in openings.FreeOn(day, barberId: null))
        {
            entries.AddRange(times
                .Where(start => ShopCalendar.At(day, start.AddMinutes(schedule.Minutes)) > now)
                .Select(start => new AgendaEntry(
                    start,
                    start.AddMinutes(schedule.Minutes),
                    null,
                    null,
                    null,
                    IsOver: false,
                    barberId,
                    NameOf(names, barberId))));
        }

        return new AgendaDay(
            day,
            openings.IsClosed(day),
            schedule.Week.ContainsKey(day.DayOfWeek),
            entries.OrderBy(entry => entry.StartsAt).ThenBy(entry => entry.BarberName).ToList(),
            team);
    }

    // The private visits that are still to come, the first one first: where the barber has to go.
    public async Task<IReadOnlyList<AgendaEntry>> GetPrivateVisitsAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = ShopCalendar.DayOf(now);
        var rows = await (
            from appointment in db.Appointments.AsNoTracking()
            where appointment.HomeAddress != null && appointment.Day >= today
            join user in db.Users on appointment.CustomerId equals user.Id into users
            from user in users.DefaultIfEmpty()
            select new
            {
                Appointment = appointment,
                Name = user == null ? null : user.Name,
                Email = user == null ? null : user.Email,
            }).ToListAsync(cancellationToken);
        var names = await db.Barbers.AsNoTracking()
            .ToDictionaryAsync(barber => barber.Id, barber => barber.Name, cancellationToken);

        return rows
            .Select(row => new AgendaEntry(
                row.Appointment.StartsAt,
                row.Appointment.EndsAt,
                row.Appointment,
                row.Name,
                row.Email,
                ShopCalendar.At(row.Appointment.Day, row.Appointment.EndsAt) <= now,
                row.Appointment.BarberId,
                NameOf(names, row.Appointment.BarberId)))
            .Where(entry => !entry.IsOver)
            .OrderBy(entry => entry.Appointment!.Day)
            .ThenBy(entry => entry.StartsAt)
            .ToList();
    }

    // Keeps a free time for the shop, for example for someone who walks in or phones, in the
    // agenda of this barber.
    public async Task<bool> KeepAsync(
        DateOnly day, TimeOnly start, int? barberId = null, CancellationToken cancellationToken = default)
    {
        var free = (await GetDayAsync(day, cancellationToken)).Entries.FirstOrDefault(
            entry => entry.Appointment is null && entry.StartsAt == start && entry.BarberId == barberId);

        if (free is null)
        {
            return false;
        }

        var kept = new Appointment
        {
            ShopId = currentShop.Require(),
            BarberId = free.BarberId,
            Day = day,
            StartsAt = free.StartsAt,
            EndsAt = free.EndsAt,
            CreatedAt = clock.GetUtcNow(),
        };
        return await TryAddAsync(kept, cancellationToken);
    }

    // Cancels a customer's appointment, who hears about it by email, or gives back a time the
    // shop kept for itself.
    public async Task<CancelResult> CancelByShopAsync(int id, CancellationToken cancellationToken = default)
    {
        var appointment = await db.Appointments.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (appointment is null
            || ShopCalendar.At(appointment.Day, appointment.EndsAt) <= clock.GetUtcNow()
            || !await TryRemoveAsync(appointment, cancellationToken))
        {
            return new CancelResult(false);
        }

        return new CancelResult(
            true,
            appointment.CustomerId is null || await TellAsync(appointment, AppointmentMail.CancelledByShop));
    }

    // No new appointments on this date. Those that are booked stay until the barber cancels them.
    public async Task CloseDayAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        if (await db.ClosedDays.AnyAsync(c => c.Day == day, cancellationToken))
        {
            return;
        }

        db.ClosedDays.Add(new ClosedDay { ShopId = currentShop.Require(), Day = day });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException || exception.InnerException is DbUpdateException)
        {
            // A second tap closed it already.
            db.ChangeTracker.Clear();
            if (!await db.ClosedDays.AnyAsync(c => c.Day == day, cancellationToken))
            {
                throw;
            }
        }
    }

    public Task OpenDayAsync(DateOnly day, CancellationToken cancellationToken = default) =>
        db.ClosedDays.Where(c => c.Day == day).ExecuteDeleteAsync(cancellationToken);

    // ---- The platform

    // For a shop that is being switched off: every appointment that has not started goes, also
    // the times the shop kept for itself, and each customer hears about theirs by email. Returns
    // how many customers lost an appointment, and how many of those could not be emailed. No
    // cancellation: a request that stops halfway must not leave some of them standing.
    public async Task<(int Cancelled, int NotMailed)> CancelAllUpcomingAsync()
    {
        var now = clock.GetUtcNow();
        var today = ShopCalendar.DayOf(now);
        var upcoming = (await db.Appointments.Where(a => a.Day >= today).ToListAsync())
            .Where(a => ShopCalendar.At(a.Day, a.StartsAt) > now)
            .OrderBy(a => a.Day)
            .ThenBy(a => a.StartsAt)
            .ToList();

        var cancelled = 0;
        var notMailed = 0;
        foreach (var appointment in upcoming)
        {
            if (!await TryRemoveAsync(appointment, CancellationToken.None) || appointment.CustomerId is null)
            {
                continue;
            }

            cancelled++;
            if (!await TellAsync(appointment, AppointmentMail.CancelledShopDisabled))
            {
                notMailed++;
            }
        }

        return (cancelled, notMailed);
    }

    // ---- Shared

    private Task<bool> IsDisabledAsync(CancellationToken cancellationToken)
    {
        var shopId = currentShop.Require();
        return db.Shops.AnyAsync(shop => shop.Id == shopId && shop.DisabledAt != null, cancellationToken);
    }

    // Everything that decides which times are free on the days between these two.
    private async Task<Openings> GetOpeningsAsync(
        Schedule schedule, DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var closed = await db.ClosedDays.AsNoTracking()
            .Where(c => c.Day >= first && c.Day <= last)
            .Select(c => c.Day)
            .ToListAsync(cancellationToken);
        var taken = await db.Appointments.AsNoTracking()
            .Where(a => a.Day >= first && a.Day <= last)
            .ToListAsync(cancellationToken);
        var barbers = await db.Barbers.AsNoTracking()
            .OrderBy(barber => barber.Name)
            .ThenBy(barber => barber.Id)
            .ToListAsync(cancellationToken);
        var leave = await db.BarberLeaves.AsNoTracking()
            .Where(away => away.LastDay >= first && away.FirstDay <= last)
            .ToListAsync(cancellationToken);

        return new Openings(schedule, closed, taken, barbers, leave);
    }

    private static string? NameOf(IReadOnlyDictionary<int, string> names, int? barberId) =>
        barberId is { } id ? names.GetValueOrDefault(id) : null;

    // False when the time was taken between looking and saving: the database refuses a second one.
    private async Task<bool> TryAddAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        db.Appointments.Add(appointment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        // SQL Server wraps errors that may pass, such as a deadlock, in a second exception.
        catch (Exception exception) when (exception is DbUpdateException || exception.InnerException is DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.Appointments.AnyAsync(
                    a => a.Day == appointment.Day && a.StartsAt == appointment.StartsAt
                        && (a.BarberId == appointment.BarberId
                            || (appointment.CustomerId != null && a.CustomerId == appointment.CustomerId)),
                    cancellationToken))
            {
                return false;
            }

            // The barber was removed while this ran.
            if (appointment.BarberId is { } barberId
                && !await db.Barbers.AnyAsync(barber => barber.Id == barberId, cancellationToken))
            {
                return false;
            }

            throw;
        }
    }

    // False when it was gone already, for example because both pressed cancel.
    private async Task<bool> TryRemoveAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        db.Appointments.Remove(appointment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    // The booking or cancellation is stored. A failure here must not turn it into an error.
    private async Task<bool> TellAsync(Appointment appointment, AppointmentMail mail)
    {
        try
        {
            var email = await db.Users.AsNoTracking()
                .Where(user => user.Id == appointment.CustomerId)
                .Select(user => user.Email)
                .SingleOrDefaultAsync();
            var shopName = await db.Shops.AsNoTracking()
                .Where(shop => shop.Id == appointment.ShopId)
                .Select(shop => shop.Name)
                .SingleAsync();
            var barber = await db.Barbers.AsNoTracking()
                .Where(b => b.Id == appointment.BarberId)
                .Select(b => b.Name)
                .SingleOrDefaultAsync();
            return email is not null && await mailer.SendAsync(
                email,
                shopName,
                mail,
                appointment.Day,
                appointment.StartsAt,
                appointment.Language ?? Languages.Default,
                appointment.HomeAddress,
                barber);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "No email was sent about appointment {AppointmentId}.", appointment.Id);
            return false;
        }
    }

    private Task RemoveOldAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var oldest = today.AddDays(-KeepDays);
        return db.Appointments.Where(a => a.Day < oldest).ExecuteDeleteAsync(cancellationToken);
    }

    // The hours, closed days, appointments and barbers of a stretch of days, to say what is free.
    private sealed record Openings(
        Schedule Schedule,
        IReadOnlyList<DateOnly> Closed,
        IReadOnlyList<Appointment> Taken,
        IReadOnlyList<Barber> Barbers,
        IReadOnlyList<BarberLeave> Leave)
    {
        public bool IsClosed(DateOnly day) => Closed.Contains(day);

        public bool IsWorking(Barber barber, DateOnly day) => Agenda.IsWorking(barber, day, Leave);

        // The free times of a day in each agenda: that of every barber who is there, or only of the
        // one asked for. A shop without barbers has one agenda, with no barber. With the time a
        // request is made, only the times a customer can still choose then.
        public IEnumerable<(int? BarberId, IReadOnlyList<TimeOnly> Times)> FreeOn(
            DateOnly day, int? barberId, DateTimeOffset? now = null)
        {
            if (IsClosed(day) || !Schedule.Week.TryGetValue(day.DayOfWeek, out var hours))
            {
                return [];
            }

            IEnumerable<int?> agendas = Barbers.Count == 0
                ? (barberId is null ? [null] : [])
                : Barbers
                    .Where(barber => (barberId is null || barber.Id == barberId) && IsWorking(barber, day))
                    .Select(barber => (int?)barber.Id);

            return agendas.Select(agenda => (agenda, (IReadOnlyList<TimeOnly>)Agenda
                .FreeTimes(day, hours, Schedule.Minutes, Taken.Where(a => a.BarberId == agenda))
                .Where(start => now is null || ShopCalendar.At(day, start) >= now + Agenda.ShortestNotice)
                .ToList()));
        }

        // How many appointments an agenda has on a day.
        public int Booked(DateOnly day, int? barberId) =>
            Taken.Count(a => a.Day == day && a.BarberId == barberId);
    }
}
