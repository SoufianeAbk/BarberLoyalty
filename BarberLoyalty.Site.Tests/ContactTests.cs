using System.Net;
using BarberLoyalty.Site.Services;

namespace BarberLoyalty.Site.Tests;

// Each test has its own website: the number of messages that may be sent is counted for all of them.
public sealed class ContactTests : IAsyncLifetime
{
    private readonly RunningSite site = new();

    private static readonly (string, string)[] Filled =
        [("Name", " Bo Peeters "), ("Shop", ""), ("Email", "bo@example.test"), ("Message", "Hoe begin ik?")];

    public Task InitializeAsync() => site.InitializeAsync();

    public Task DisposeAsync() => site.DisposeAsync();

    [Fact]
    public async Task A_message_is_sent_once_and_the_page_says_so()
    {
        var browser = site.NewBrowser();
        using var answer = await browser.PostFormAsync("/nl/contact", Filled);

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("/nl/contact?sent=true", answer.Headers.Location?.ToString());
        Assert.Equal(new ContactMessage("Bo Peeters", null, "bo@example.test", "Hoe begin ik?"), Assert.Single(site.Mail.Sent));

        var page = await browser.ReadPageAsync("/nl/contact?sent=true");
        Assert.Contains("Je bericht is verstuurd", page);
        Assert.DoesNotContain("<form", page);
    }

    [Theory]
    [InlineData("/nl/contact", "Vul je naam in.", "Dit is geen geldig e-mailadres.", "Vul je vraag in.")]
    [InlineData("/fr/contact", "Indiquez votre nom.", "Cette adresse e-mail n’est pas valide.", "Indiquez votre question.")]
    [InlineData("/en/contact", "Fill in your name.", "This is not a valid email address.", "Fill in your question.")]
    public async Task What_is_missing_is_asked_for_in_the_language_of_the_page(string address, params string[] messages)
    {
        using var answer = await site.NewBrowser().PostFormAsync(address, ("Name", " "), ("Email", "bo"), ("Shop", "Knip & Co"));
        var page = WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.All(messages, message => Assert.Contains(message, page));
        // What was right does not have to be typed again.
        Assert.Contains("value=\"Knip & Co\"", page);
        Assert.Empty(site.Mail.Sent);
    }

    [Fact]
    public async Task A_text_that_is_too_long_is_not_sent()
    {
        using var answer = await site.NewBrowser().PostFormAsync(
            "/nl/contact", ("Name", "Bo"), ("Email", "bo@example.test"), ("Message", new string('a', 3001)));

        Assert.Contains("Deze tekst heeft hoogstens 3000 tekens.", await answer.Content.ReadAsStringAsync());
        Assert.Empty(site.Mail.Sent);
    }

    [Fact]
    public async Task What_someone_types_never_becomes_part_of_the_page()
    {
        using var answer = await site.NewBrowser().PostFormAsync("/nl/contact", ("Name", "\"><script>x</script>"), ("Email", "bo"));

        Assert.DoesNotContain("<script>x", await answer.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_program_that_fills_in_every_field_sends_nothing()
    {
        using var answer = await site.NewBrowser().PostFormAsync("/nl/contact", [.. Filled, ("Website", "https://spam.example")]);

        // It cannot tell the difference.
        Assert.Equal("/nl/contact?sent=true", answer.Headers.Location?.ToString());
        Assert.Empty(site.Mail.Sent);
    }

    [Fact]
    public async Task After_a_few_messages_the_form_stops_sending()
    {
        for (var message = 0; message < ContactLimiter.MaxPerAddress; message++)
        {
            using var sent = await site.NewBrowser().PostFormAsync("/nl/contact", Filled);
            Assert.Equal(HttpStatusCode.Redirect, sent.StatusCode);
        }

        using var answer = await site.NewBrowser().PostFormAsync("/nl/contact", Filled);

        Assert.Contains("Er zijn te veel berichten verstuurd.", await answer.Content.ReadAsStringAsync());
        Assert.Equal(ContactLimiter.MaxPerAddress, site.Mail.Sent.Count);
    }

    [Fact]
    public async Task A_message_that_could_not_be_sent_stays_in_the_form()
    {
        site.Mail.Works = false;
        using var answer = await site.NewBrowser().PostFormAsync("/nl/contact", Filled);
        var page = WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync());

        Assert.Contains("Je bericht kon niet verstuurd worden.", page);
        Assert.Contains("Hoe begin ik?", page);
    }

    [Fact]
    public async Task Another_website_cannot_send_the_form()
    {
        using var answer = await site.NewBrowser().PostAsync("/nl/contact", new FormUrlEncodedContent(
            Filled.Select(field => KeyValuePair.Create(field.Item1, field.Item2))));

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Contains("Er ging iets mis", await answer.Content.ReadAsStringAsync());
        Assert.Empty(site.Mail.Sent);
    }

    [Fact]
    public async Task A_link_cannot_fill_in_the_form()
    {
        var page = await site.NewBrowser().ReadPageAsync("/nl/contact?Name=Someone&Message=Buy+this");

        Assert.DoesNotContain("Someone", page);
        Assert.DoesNotContain("Buy this", page);
        Assert.DoesNotContain("field-validation-error", page);
    }
}
