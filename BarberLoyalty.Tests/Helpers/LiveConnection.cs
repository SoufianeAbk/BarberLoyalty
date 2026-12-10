using System.Text;
using System.Text.Json;

namespace BarberLoyalty.Tests.Helpers;

// The admin screen's live connection, spoken over plain requests (SignalR long polling).
internal sealed class LiveConnection
{
    // Each message of the protocol ends with this character.
    private const string End = "\u001e";

    private readonly Browser browser;
    private readonly string path;

    private LiveConnection(Browser browser, string path)
    {
        this.browser = browser;
        this.path = path;
    }

    // The first request of a connection. Only the barber of a shop gets a token back.
    public static Task<HttpResponseMessage> NegotiateAsync(Browser browser) =>
        browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/hubs/admin/negotiate?negotiateVersion=1"));

    public static async Task<LiveConnection> OpenAsync(Browser browser)
    {
        var negotiate = await NegotiateAsync(browser);
        using var answer = JsonDocument.Parse(await negotiate.Content.ReadAsStringAsync());
        var token = answer.RootElement.GetProperty("connectionToken").GetString()!;
        var connection = new LiveConnection(browser, "/hubs/admin?id=" + Uri.EscapeDataString(token));

        // The first request only starts the connection. Then the handshake.
        await browser.PageAsync(connection.path);
        await connection.SendAsync("{\"protocol\":\"json\",\"version\":1}");
        await connection.ReceiveAsync("{}" + End);

        // The server reads what comes next only when the connection is set up, which includes
        // joining the shop's group, so once it answers, this screen gets the shop's visits.
        // The method asked for does not exist: the answer is an error, and that will do.
        await connection.SendAsync(
            "{\"type\":1,\"invocationId\":\"ready\",\"target\":\"nothing\",\"arguments\":[]}");
        await connection.ReceiveAsync("\"invocationId\":\"ready\"");
        return connection;
    }

    // Reads until a message containing the text has arrived, and returns everything that came.
    public async Task<string> ReceiveAsync(string text)
    {
        var received = new StringBuilder();
        for (var request = 0; request < 5 && !received.ToString().Contains(text); request++)
        {
            received.Append(await browser.PageAsync(path));
        }

        Assert.Contains(text, received.ToString());
        return received.ToString();
    }

    private Task SendAsync(string message) => browser.SendAsync(
        new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(message + End) });
}
