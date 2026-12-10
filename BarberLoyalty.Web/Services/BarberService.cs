using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Services;

public enum BarberResult
{
    Saved,

    // No name, or one that is too long.
    BadName,

    // Another barber of the shop has that name.
    NameTaken,
    NotFound,
}

public enum LeaveResult
{
    Added,

    // The last day is before the first one, or both are over, or it is more than a year away.
    BadDates,
    NotFound,
}

public enum RemoveBarberResult
{
    Removed,

    // Customers have appointments with them that are still to come, which have to be cancelled first.
    HasAppointments,
    NotFound,
}

// The barbers of the current shop: who customers can choose when they book, and when they are not
// there.
public sealed class BarberService(ApplicationDbContext db, ICurrentShop currentShop, TimeProvider clock)
{
    public async Task<IReadOnlyList<Barber>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Barbers.AsNoTracking()
            .OrderBy(barber => barber.Name)
            .ThenBy(barber => barber.Id)
            .ToListAsync(cancellationToken);

    public Task<Barber?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        db.Barbers.AsNoTracking().SingleOrDefaultAsync(barber => barber.Id == id, cancellationToken);

    // The time away that is not over yet, the first one first.
    public async Task<IReadOnlyList<BarberLeave>> GetLeaveAsync(
        int barberId, CancellationToken cancellationToken = default)
    {
        var today = ShopCalendar.DayOf(clock.GetUtcNow());
        return await db.BarberLeaves.AsNoTracking()
            .Where(leave => leave.BarberId == barberId && leave.LastDay >= today)
            .OrderBy(leave => leave.FirstDay)
            .ThenBy(leave => leave.Id)
            .ToListAsync(cancellationToken);
    }

    // The first barber of a shop takes over what is in its agenda: until now there was one, and
    // that was theirs.
    public async Task<BarberResult> AddAsync(string? typedName, CancellationToken cancellationToken = default)
    {
        if (CleanName(typedName) is not { } name)
        {
            return BarberResult.BadName;
        }

        if (await db.Barbers.AnyAsync(barber => barber.Name == name, cancellationToken))
        {
            return BarberResult.NameTaken;
        }

        var shopId = currentShop.Require();
        try
        {
            // The barber and the agenda they take over, or neither. Written this way because the
            // database may ask to try again (see ServiceRegistration).
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

                var first = !await db.Barbers.AnyAsync(cancellationToken);
                var barber = new Barber { ShopId = shopId, Name = name };
                db.Barbers.Add(barber);
                await db.SaveChangesAsync(cancellationToken);
                if (first)
                {
                    await db.Appointments
                        .Where(appointment => appointment.BarberId == null)
                        .ExecuteUpdateAsync(
                            set => set.SetProperty(appointment => appointment.BarberId, barber.Id),
                            cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
            });
        }
        catch (Exception exception) when (exception is DbUpdateException || exception.InnerException is DbUpdateException)
        {
            // A second tap added them already.
            db.ChangeTracker.Clear();
            if (await db.Barbers.AnyAsync(barber => barber.Name == name, cancellationToken))
            {
                return BarberResult.NameTaken;
            }

            throw;
        }

        return BarberResult.Saved;
    }

    // daysOff are the days of the week they never work. Appointments that are already booked on
    // such a day stay until the shop cancels them.
    public async Task<BarberResult> UpdateAsync(
        int id,
        string? typedName,
        IReadOnlyCollection<DayOfWeek> daysOff,
        CancellationToken cancellationToken = default)
    {
        if (CleanName(typedName) is not { } name)
        {
            return BarberResult.BadName;
        }

        var barber = await db.Barbers.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (barber is null)
        {
            return BarberResult.NotFound;
        }

        if (await db.Barbers.AnyAsync(b => b.Id != id && b.Name == name, cancellationToken))
        {
            return BarberResult.NameTaken;
        }

        barber.Name = name;
        barber.DaysOff = Barber.DaysOffOf(daysOff);
        await db.SaveChangesAsync(cancellationToken);
        return BarberResult.Saved;
    }

    // A holiday or other time away. Appointments that are already booked in it stay.
    public async Task<LeaveResult> AddLeaveAsync(
        int barberId, DateOnly first, DateOnly last, CancellationToken cancellationToken = default)
    {
        var today = ShopCalendar.DayOf(clock.GetUtcNow());
        if (last < first || last < today || last > today.AddYears(1))
        {
            return LeaveResult.BadDates;
        }

        if (!await db.Barbers.AnyAsync(barber => barber.Id == barberId, cancellationToken))
        {
            return LeaveResult.NotFound;
        }

        // Time away that is over is of no use to anyone.
        await db.BarberLeaves.Where(leave => leave.LastDay < today).ExecuteDeleteAsync(cancellationToken);

        // The same days again, after a second tap, are there already.
        if (!await db.BarberLeaves.AnyAsync(
                leave => leave.BarberId == barberId && leave.FirstDay == first && leave.LastDay == last,
                cancellationToken))
        {
            db.BarberLeaves.Add(new BarberLeave
            {
                ShopId = currentShop.Require(),
                BarberId = barberId,
                FirstDay = first,
                LastDay = last,
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return LeaveResult.Added;
    }

    public async Task<bool> RemoveLeaveAsync(
        int barberId, int leaveId, CancellationToken cancellationToken = default) =>
        await db.BarberLeaves
            .Where(leave => leave.Id == leaveId && leave.BarberId == barberId)
            .ExecuteDeleteAsync(cancellationToken) > 0;

    // How many appointments of customers are still to come on days this barber is not there. The
    // shop has to tell those customers, by cancelling in the agenda.
    public async Task<int> CountAppointmentsWhileAwayAsync(
        int barberId, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(barberId, cancellationToken) is not { } barber)
        {
            return 0;
        }

        var leave = await GetLeaveAsync(barberId, cancellationToken);
        var now = clock.GetUtcNow();
        return (await UpcomingWithCustomersAsync(barberId, cancellationToken))
            .Count(appointment => ShopCalendar.At(appointment.Day, appointment.StartsAt) > now
                && !Agenda.IsWorking(barber, appointment.Day, leave));
    }

    // Only without appointments to come: those are the customers', who hear about it when the shop
    // cancels them. What is over goes with the barber, and so do times the shop kept for itself.
    public async Task<RemoveBarberResult> RemoveAsync(int id, CancellationToken cancellationToken = default)
    {
        if (!await db.Barbers.AnyAsync(barber => barber.Id == id, cancellationToken))
        {
            return RemoveBarberResult.NotFound;
        }

        if ((await UpcomingWithCustomersAsync(id, cancellationToken)).Count > 0)
        {
            return RemoveBarberResult.HasAppointments;
        }

        // Only these: one that a customer books while this runs stays, and then the barber does too.
        var now = clock.GetUtcNow();
        var gone = (await db.Appointments.AsNoTracking()
                .Where(appointment => appointment.BarberId == id)
                .ToListAsync(cancellationToken))
            .Where(appointment => appointment.CustomerId is null
                || ShopCalendar.At(appointment.Day, appointment.EndsAt) <= now)
            .Select(appointment => appointment.Id)
            .ToList();

        try
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await db.Appointments
                    .Where(appointment => gone.Contains(appointment.Id))
                    .ExecuteDeleteAsync(cancellationToken);
                await db.Barbers.Where(barber => barber.Id == id).ExecuteDeleteAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if ((await UpcomingWithCustomersAsync(id, cancellationToken)).Count > 0)
            {
                return RemoveBarberResult.HasAppointments;
            }

            throw;
        }

        return RemoveBarberResult.Removed;
    }

    // The appointments of customers with this barber that are not over yet.
    private async Task<IReadOnlyList<Appointment>> UpcomingWithCustomersAsync(
        int barberId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = ShopCalendar.DayOf(now);
        return (await db.Appointments.AsNoTracking()
                .Where(a => a.BarberId == barberId && a.CustomerId != null && a.Day >= today)
                .ToListAsync(cancellationToken))
            .Where(a => ShopCalendar.At(a.Day, a.EndsAt) > now)
            .ToList();
    }

    // The name made tidy like a customer's, or null when it will not do.
    private static string? CleanName(string? typed)
    {
        var name = CustomerName.Clean(typed);
        return name.Length is > 0 and <= Barber.MaxNameLength ? name : null;
    }
}
