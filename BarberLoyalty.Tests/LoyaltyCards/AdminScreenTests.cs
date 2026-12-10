using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.LoyaltyCards;

// What the admin screen learns about a code and its visit.
[Collection(DatabaseCollection.Name)]
public class AdminScreenTests(DatabaseFixture database)
{
    private readonly TestShop shop = new(database);

    [Fact]
    public async Task An_accepted_scan_is_shown_with_the_name_and_the_progress()
    {
        var customer = await shop.AddCustomerAsync("Jan Peeters");
        await shop.SetPaperCardAsync(customer, 3);
        var token = await shop.NewCodeAsync();

        await shop.ScanAsync(customer, token.Code);

        Assert.Equal([new RecordedVisit(shop.Id, token.Id, "Jan Peeters", 4, IsFreeVisit: false)], shop.Screen.Visits);
    }

    [Fact]
    public async Task The_visit_after_a_full_card_is_shown_as_free()
    {
        var customer = await shop.AddCustomerAsync("Jan Peeters");
        await shop.SetPaperCardAsync(customer, 7);
        var token = await shop.NewCodeAsync();

        await shop.ScanAsync(customer, token.Code);

        Assert.Equal([new RecordedVisit(shop.Id, token.Id, "Jan Peeters", 0, IsFreeVisit: true)], shop.Screen.Visits);
    }

    [Fact]
    public async Task A_refused_scan_is_not_shown()
    {
        var customer = await shop.AddCustomerAsync();
        var token = await shop.NewCodeAsync();
        shop.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(VisitStatus.Expired, (await shop.ScanAsync(customer, token.Code)).Status);
        Assert.Equal(VisitStatus.UnknownCode, (await shop.ScanAsync(customer, "NOSUCHCODE")).Status);

        Assert.Empty(shop.Screen.Visits);
    }

    [Fact]
    public async Task A_visit_counts_even_when_the_screen_cannot_be_told()
    {
        var customer = await shop.AddCustomerAsync();
        shop.Screen.Fails = true;

        var result = await shop.VisitAsync(customer);

        Assert.Equal(VisitStatus.Accepted, result.Status);
        Assert.Equal(1, await shop.PointsAsync(customer));
    }

    [Fact]
    public async Task A_code_keeps_the_result_of_its_visit_when_the_card_changes_later()
    {
        var customer = await shop.AddCustomerAsync("An");
        var token = await shop.NewCodeAsync();
        await shop.ScanAsync(customer, token.Code);
        await shop.CorrectAsync(customer, 3);

        var state = await shop.CodeStateAsync(token.Id);

        Assert.Equal(new RecordedVisit(shop.Id, token.Id, "An", 1, IsFreeVisit: false), state!.Visit);
    }

    [Fact]
    public async Task A_customer_without_a_name_is_shown_by_email_address()
    {
        var customer = await shop.AddCustomerAsync("");

        await shop.VisitAsync(customer);

        Assert.EndsWith("@example.com", Assert.Single(shop.Screen.Visits).CustomerName);
    }

    [Fact]
    public async Task A_code_counts_down_until_it_expires()
    {
        var token = await shop.NewCodeAsync();

        shop.Clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(TimeSpan.FromSeconds(45), (await shop.CodeStateAsync(token.Id))!.TimeLeft);

        shop.Clock.Advance(TimeSpan.FromMinutes(5));
        var expired = await shop.CodeStateAsync(token.Id);
        Assert.Equal(TimeSpan.Zero, expired!.TimeLeft);
        Assert.Null(expired.Visit);
    }

    [Fact]
    public async Task There_is_nothing_to_show_for_a_code_that_does_not_exist()
    {
        Assert.Null(await shop.CodeStateAsync(int.MaxValue));
    }
}
