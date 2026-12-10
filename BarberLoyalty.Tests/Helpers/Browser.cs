using System.Net;
using System.Net.WebSockets;
using System.Text.RegularExpressions;

namespace BarberLoyalty.Tests.Helpers;

// A browser reduced to what these tests need: it keeps cookies and posts forms with the
// antiforgery token of a page. Redirects are not followed, so that a test can see them.
internal sealed partial class Browser(string address, CapturedCodes codes) : IDisposable
{
    private readonly HttpClient client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        BaseAddress = new Uri(address),
        Timeout = TimeSpan.FromSeconds(30),
    };

    // Kept here, because HttpClient would not send Secure cookies over plain HTTP.
    private readonly Dictionary<string, string> cookies = [];

    [GeneratedRegex("""name="__RequestVerificationToken" type="hidden" value="(?<token>[^"]+)" """)]
    private static partial Regex AntiforgeryField();

    // From now on this browser asks for these languages, as the settings of a phone make it do,
    // for example "nl-BE,nl;q=0.9".
    public void Speaks(string languages) => client.DefaultRequestHeaders.Add("Accept-Language", languages);

    // From now on this browser is behind the proxy of a server, which tells the app where the
    // browser really is and that it used HTTPS.
    public void ComesThroughProxy(string clientAddress)
    {
        client.DefaultRequestHeaders.Add("X-Forwarded-For", clientAddress);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
    }

    // Opens a WebSocket to the app with the cookies of this browser.
    public async Task<ClientWebSocket> OpenSocketAsync(string path)
    {
        var socket = new ClientWebSocket();
        if (cookies.Count > 0)
        {
            socket.Options.SetRequestHeader("Cookie", CookieHeader());
        }

        var target = new UriBuilder(new Uri(client.BaseAddress!, path)) { Scheme = "ws" };
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await socket.ConnectAsync(target.Uri, limit.Token);
        return socket;
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        if (cookies.Count > 0)
        {
            request.Headers.Add("Cookie", CookieHeader());
        }

        var response = await client.SendAsync(request);

        if (response.Headers.TryGetValues("Set-Cookie", out var headers))
        {
            foreach (var header in headers)
            {
                var cookie = header.Split(';')[0].Split('=', 2);
                if (cookie[1].Length == 0)
                {
                    cookies.Remove(cookie[0]);
                }
                else
                {
                    cookies[cookie[0]] = cookie[1];
                }
            }
        }

        return response;
    }

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(new HttpRequestMessage(HttpMethod.Get, path));

    // The HTML (or text) of a page that must open.
    public async Task<string> PageAsync(string path)
    {
        var response = await GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    // Posts a form with the antiforgery token of a page, as submitting a form on that page does.
    public Task<HttpResponseMessage> PostAsync(string path, string page, params (string Name, string Value)[] fields)
    {
        var token = AntiforgeryField().Match(page).Groups["token"].Value;
        Assert.NotEmpty(token);
        return PostWithoutTokenAsync(path, [.. fields, ("__RequestVerificationToken", token)]);
    }

    public Task<HttpResponseMessage> PostWithoutTokenAsync(string path, params (string Name, string Value)[] fields) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(fields.Select(field => KeyValuePair.Create(field.Name, field.Value))),
        });

    // Signs in with the code from the "email", and returns the answer to that code.
    public async Task<HttpResponseMessage> SignInAsync(string email)
    {
        var login = await PageAsync("/Account/Login");
        var codePage = await (await PostAsync("/Account/Login", login, ("Email", email))).Content.ReadAsStringAsync();
        var answer = await PostAsync("/Account/Code", codePage, ("Email", email), ("Code", codes.For(email)!));
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        return answer;
    }

    // Registers a new customer with the code from the "email", and returns the answer to that code.
    public async Task<HttpResponseMessage> RegisterAsync(string name, string email)
    {
        var form = await PageAsync("/Account/Register");
        var codePage = await (await PostAsync("/Account/Register", form, ("Name", name), ("Email", email)))
            .Content.ReadAsStringAsync();
        var answer = await PostAsync(
            "/Account/Code", codePage, ("Email", email), ("Name", name), ("Code", codes.For(email)!));
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        return answer;
    }

    public void Dispose() => client.Dispose();

    private string CookieHeader() => string.Join("; ", cookies.Select(cookie => $"{cookie.Key}={cookie.Value}"));
}
