using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Website;

// The app in Dutch, French and English: which one someone gets, the switch in the footer, and
// what goes out in that language. Pages are decoded before they are compared.
public class LanguageTests(RunningApp app) : IClassFixture<RunningApp>
{
    [Theory]
    [InlineData("nl-BE,nl;q=0.9,en;q=0.8", "nl", "Jouw klantenkaart")]
    [InlineData("fr-BE", "fr", "Votre carte de fidélité")]
    [InlineData("en-US", "en", "Your loyalty card")]
    // A phone in a language the app does not speak: the next one it asks for, or else English.
    [InlineData("tr-TR,fr;q=0.8", "fr", "Votre carte de fidélité")]
    [InlineData("de-DE", "en", "Your loyalty card")]
    [InlineData(null, "en", "Your loyalty card")]
    public async Task The_app_speaks_the_language_of_the_phone(string? asked, string language, string title)
    {
        using var visitor = app.NewBrowser();
        if (asked is not null)
        {
            visitor.Speaks(asked);
        }

        var page = Decode(await visitor.PageAsync("/"));

        Assert.Contains($"<html lang=\"{language}\"", page);
        Assert.Contains($"<h1 class=\"h2\">{title}</h1>", page);
    }

    [Fact]
    public async Task The_switch_in_the_footer_wins_over_the_phone_and_is_remembered()
    {
        using var visitor = app.NewBrowser();
        visitor.Speaks("fr-BE");
        var french = await visitor.PageAsync("/Account/Login");
        Assert.Contains("<html lang=\"fr\"", french);
        // The language in use is marked for screen readers and in bold.
        Assert.Matches("value=\"fr\" lang=\"fr\"[^>]*aria-current=\"true\"", french);

        var answer = await visitor.PostAsync(
            "/Language/Set", french, ("language", "nl"), ("returnUrl", "/Account/Login"));

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("/Account/Login", answer.Headers.Location!.OriginalString);
        var cookie = Assert.Single(
            answer.Headers.GetValues("Set-Cookie"), header => header.StartsWith(".AspNetCore.Culture=", StringComparison.Ordinal));
        Assert.Contains("expires=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        var dutch = Decode(await visitor.PageAsync("/Account/Login"));
        Assert.Contains("<html lang=\"nl\"", dutch);
        Assert.Contains("Vul je e-mailadres in.", dutch);
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("//example.com/")]
    [InlineData("")]
    public async Task The_switch_never_sends_anyone_to_another_website(string returnUrl)
    {
        using var visitor = app.NewBrowser();
        var page = await visitor.PageAsync("/Home/Privacy");

        var answer = await visitor.PostAsync("/Language/Set", page, ("language", "nl"), ("returnUrl", returnUrl));

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("/", answer.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_switch_takes_only_the_languages_of_the_app_and_only_from_a_page_of_the_app()
    {
        using var visitor = app.NewBrowser();
        var page = await visitor.PageAsync("/Account/Login");

        var other = await visitor.PostAsync("/Language/Set", page, ("language", "de"), ("returnUrl", "/"));
        var withoutToken = await visitor.PostWithoutTokenAsync("/Language/Set", ("language", "nl"), ("returnUrl", "/"));

        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
    }

    [Fact]
    public async Task The_page_that_asks_for_the_code_has_no_switch_which_would_lose_that_step()
    {
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        var codePage = await (await visitor.PostAsync("/Account/Login", login, ("Email", "iemand@example.test")))
            .Content.ReadAsStringAsync();

        Assert.Contains("action=\"/Language/Set\"", login);
        Assert.DoesNotContain("/Language/Set", codePage);
    }

    [Fact]
    public async Task The_sign_in_email_is_written_in_the_language_of_the_person_who_asks_for_it()
    {
        var mailbox = new LanguageOfTheSender();
        var running = new RunningApp("Development")
        {
            ReplaceServices = services => services.AddSingleton<ISignInCodeSender>(mailbox),
        };
        await running.InitializeAsync();
        try
        {
            using var dutch = running.NewBrowser();
            dutch.Speaks("nl-BE");
            var register = await dutch.PageAsync("/Account/Register");
            await dutch.PostAsync("/Account/Register", register, ("Name", "Nele"), ("Email", "nele@example.test"));

            // Signing in does not wait for the email, so this is the other way a code goes out.
            using var french = running.NewBrowser();
            french.Speaks("fr-BE");
            var login = await french.PageAsync("/Account/Login");
            await french.PostAsync("/Account/Login", login, ("Email", RunningApp.AdminEmail));

            Assert.Equal("nl", mailbox.Language["nele@example.test"]);
            Assert.Equal("fr", mailbox.Language[RunningApp.AdminEmail]);
        }
        finally
        {
            await running.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_answer_to_a_scan_and_the_card_are_in_the_language_of_the_phone()
    {
        using var customer = app.NewBrowser();
        customer.Speaks("nl-BE");
        var email = $"{Guid.NewGuid():N}@example.test";
        await customer.RegisterAsync("Nele Peeters", email);
        await app.JoinAsync(email);

        var card = Decode(await customer.PageAsync("/Shops/1"));
        var scanner = await customer.PageAsync("/Scan");
        var answer = await customer.PostAsync("/Scan/Redeem", scanner, ("code", "bestaat-niet"));

        Assert.Contains("Hallo, Nele Peeters", card);
        Assert.Contains("Nog 7 bezoeken, dan is je volgende knipbeurt gratis.", card);
        Assert.Contains("data-msg-searching=\"Richt de camera op de QR-code.\"", Decode(scanner));
        Assert.Contains("Deze code is niet geldig.", await answer.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_privacy_policy_in_every_language_names_the_cookies_of_the_choices_someone_makes()
    {
        var sentences = new Dictionary<string, string>
        {
            ["en"] = "a third cookie remembers that choice for a year. A fourth does the same if you switch between light and dark",
            ["nl"] = "dan onthoudt een derde cookie die keuze een jaar lang. Een vierde doet hetzelfde als je zelf licht of donker kiest",
            ["fr"] = "un troisième cookie retient ce choix pendant un an. Un quatrième fait de même si vous choisissez vous-même le mode clair ou sombre",
        };

        foreach (var (language, sentence) in sentences)
        {
            using var visitor = app.NewBrowser();
            visitor.Speaks(language);

            Assert.Contains(sentence, Decode(await visitor.PageAsync("/Home/Privacy")));
        }
    }

    [Fact]
    public void The_QR_code_is_drawn_the_same_in_a_language_that_writes_decimals_with_a_comma()
    {
        string english, french;
        using (new SpokenLanguage("en"))
        {
            english = QrCodeSvg.Render("een-code");
        }

        using (new SpokenLanguage("fr-BE"))
        {
            french = QrCodeSvg.Render("een-code");
        }

        Assert.Equal(english, french);
    }

    private static string Decode(string html) => WebUtility.HtmlDecode(html);

    // Notes in which language each email would have been written.
    private sealed class LanguageOfTheSender : ISignInCodeSender
    {
        public ConcurrentDictionary<string, string> Language { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<bool> SendAsync(string email, string code)
        {
            Language[email] = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return Task.FromResult(true);
        }
    }
}
