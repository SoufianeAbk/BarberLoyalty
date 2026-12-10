using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BarberLoyalty.Tests.Helpers;

// A new, empty database that is deleted again afterwards, for testing a migration. It is set up
// the way the app does it (the model depends on those settings) but not yet brought up to date:
// the test does that.
internal sealed class TemporaryDatabase : IAsyncDisposable
{
    private readonly DatabaseFixture fixture = new();

    public TemporaryDatabase() => Context = fixture.CreateContext();

    // A context of shop 1.
    public ApplicationDbContext Context { get; }

    public string ConnectionString => fixture.ConnectionString;

    public IMigrator Migrator => Context.Database.GetService<IMigrator>();

    // Brings the database to the last migration before the one with this name.
    public Task MigrateToJustBeforeAsync(string name)
    {
        var migrations = Context.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id => id.EndsWith("_" + name, StringComparison.Ordinal));
        Assert.True(index > 0, $"There is no migration called {name}.");
        return Migrator.MigrateAsync(migrations[index - 1]);
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await fixture.DisposeAsync();
    }
}
