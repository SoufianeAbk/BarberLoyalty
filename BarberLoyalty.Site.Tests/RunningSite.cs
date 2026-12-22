using System.Net;
using System.Text.RegularExpressions;
using BarberLoyalty.Site;
using BarberLoyalty.Site.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BarberLoyalty.Site.Tests;

// The whole website as Program starts it, on a free port. Its mails are caught instead of sent.
public sealed class RunningSite : IAsyncLifetime
{
    private readonly string environment;
    private readonly string[] settings;
    private WebApplication? app;

    // xUnit uses this one: nothing is filled in, so there is no app to link to.
    public RunningSite()
        : this("Production")
    {
    }

    internal RunningSite(string environment, params string[] settings)
    {
        this.environment = environment;
        this.settings = settings;
    }

    internal CaughtMessages Mail { get; } = new();

    public static string Project { get; } = FindProject();

    public async Task InitializeAsync()
    {
        app = SiteApp.Create(
            new WebApplicationOptions
            {
                ApplicationName = typeof(SiteApp).Assembly.GetName().Name,
                ContentRootPath = Project,
                EnvironmentName = environment,
                Args = ["--urls=http://127.0.0.1:0", "--Site:AppUrl=", "--Logging:LogLevel:Default=None", .. settings],
            },
            services => services.Replace(ServiceDescriptor.Singleton<IContactMailer>(Mail)));
        await app.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (app is not null)
        {
            await app.DisposeAsync();
        }
    }

    // A browser of its own, with its own cookies. It does not follow a redirect.
    internal HttpClient NewBrowser(string? languages = null)
    {
        var browser = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(app!.Urls.First()),
        };
        if (languages is not null)
        {
            browser.DefaultRequestHeaders.Add("Accept-Language", languages);
        }

        return browser;
    }

    // Every page in every language.
    public static TheoryData<string, string> Pages()
    {
        var pages = new TheoryData<string, string>();
        foreach (var page in SitePages.All)
        {
            foreach (var (language, _, _) in SiteLanguages.All)
            {
                pages.Add(SitePages.Path(page, language), language);
            }
        }

        return pages;
    }

    private static string FindProject()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BarberLoyalty.slnx")))
            {
                return Path.Combine(directory.FullName, "BarberLoyalty.Site");
            }
        }

        throw new DirectoryNotFoundException("BarberLoyalty.slnx was not found above the test output folder.");
    }
}

internal sealed class CaughtMessages : IContactMailer
{
    public List<ContactMessage> Sent { get; } = [];

    public bool Works { get; set; } = true;

    public Task<bool> SendAsync(ContactMessage message)
    {
        if (Works)
        {
            Sent.Add(message);
        }

        return Task.FromResult(Works);
    }
}

internal static partial class Html
{
    // The text as people read it.
    public static async Task<string> ReadPageAsync(this HttpClient browser, string address) =>
        WebUtility.HtmlDecode(await browser.GetStringAsync(address));

    public static async Task<HttpResponseMessage> PostFormAsync(
        this HttpClient browser, string address, params (string Name, string Value)[] fields)
    {
        var token = Token().Match(await browser.GetStringAsync(address)).Groups[1].Value;
        return await browser.PostAsync(address, new FormUrlEncodedContent(
            fields.Append(("__RequestVerificationToken", token)).Select(field => KeyValuePair.Create(field.Item1, field.Item2))));
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();
}
