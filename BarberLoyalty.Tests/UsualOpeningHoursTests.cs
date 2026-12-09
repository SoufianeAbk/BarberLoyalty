using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests;

// The opening hours that a database gets from the migration SetUsualOpeningHours: every day,
// weekends included, from 10:00 to 21:00. What is tested is the migration, so every test makes
// a database of its own and brings it up to date itself.
public class UsualOpeningHoursTests
{
    [Fact]
    public async Task A_new_database_is_open_every_day_from_10_to_21_weekends_included()
    {
        await using var database = new TemporaryDatabase();
        await database.Migrator.MigrateAsync();

        var hours = await database.Context.OpeningHours.AsNoTracking().OrderBy(day => day.Day).ToListAsync();

        Assert.Equal(Enum.GetValues<DayOfWeek>(), hours.Select(day => day.Day));
        Assert.All(hours, day =>
        {
            Assert.Equal(new TimeOnly(10, 0), day.Opens);
            Assert.Equal(new TimeOnly(21, 0), day.Closes);
            Assert.Null(day.BreakStarts);
            Assert.Null(day.BreakEnds);
        });
        Assert.Equal((Agenda.UsualOpens, Agenda.UsualCloses), (new TimeOnly(10, 0), new TimeOnly(21, 0)));
    }

    [Fact]
    public async Task Customers_can_book_at_once_on_every_day_of_the_week_up_to_half_past_eight_in_the_evening()
    {
        await using var database = new TemporaryDatabase();
        await database.Migrator.MigrateAsync();
        // Monday 15 June 2026, 10:00 in Brussels.
        var clock = new FakeClock(new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero));
        var bookings = new BookingService(
            database.Context, clock, new RecordingMailer(), NullLogger<BookingService>.Instance);

        var days = await bookings.GetBookableDaysAsync();

        Assert.Equal(Agenda.DaysAhead + 1, days.Count);
        Assert.Equal(7, days.Select(day => day.Day.DayOfWeek).Distinct().Count());
        // Today starts an hour from now, the other days at 10:00; the last half hour ends at 21:00.
        Assert.Equal(new TimeOnly(11, 0), days[0].Times[0]);
        Assert.All(days.Skip(1), day =>
        {
            Assert.Equal(new TimeOnly(10, 0), day.Times[0]);
            Assert.Equal(new TimeOnly(20, 30), day.Times[^1]);
            Assert.Equal(22, day.Times.Count);
        });
    }

    [Fact]
    public async Task Opening_hours_that_the_barber_already_saved_are_kept()
    {
        await using var database = new TemporaryDatabase();
        var migrations = database.Context.Database.GetMigrations().ToList();
        var usual = migrations.FindIndex(id => id.EndsWith("_SetUsualOpeningHours", StringComparison.Ordinal));
        Assert.True(usual > 0);

        // The database as it was before: the barber had saved their own hours.
        await database.Migrator.MigrateAsync(migrations[usual - 1]);
        database.Context.OpeningHours.Add(
            new OpeningHours { Day = DayOfWeek.Monday, Opens = new TimeOnly(8, 0), Closes = new TimeOnly(12, 0) });
        await database.Context.SaveChangesAsync();

        await database.Migrator.MigrateAsync();

        var kept = Assert.Single(await database.Context.OpeningHours.AsNoTracking().ToListAsync());
        Assert.Equal((DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(12, 0)), (kept.Day, kept.Opens, kept.Closes));
    }

    // A new, empty database that is deleted again afterwards. It is set up the way the app does it
    // (the model depends on those settings) but not yet brought up to date: the test does that.
    private sealed class TemporaryDatabase : IAsyncDisposable
    {
        private readonly DatabaseFixture fixture = new();

        public TemporaryDatabase() => Context = fixture.CreateContext();

        public ApplicationDbContext Context { get; }

        public IMigrator Migrator => Context.Database.GetService<IMigrator>();

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await fixture.DisposeAsync();
        }
    }
}
