using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace BarberLoyalty.Tests.Helpers;

// The admin screen's live connection over a WebSocket, the way a tablet makes it. Unlike long
// polling (LiveConnection) it is checked only once, when it is opened, so it shows whether the
// server closes it.
internal sealed class LiveSocket : IDisposable
{
    // Each message of the protocol ends with this character.
    private const string End = "\u001e";

    private readonly ClientWebSocket socket;

    private LiveSocket(ClientWebSocket socket) => this.socket = socket;

    public static async Task<LiveSocket> OpenAsync(Browser browser)
    {
        var negotiate = await LiveConnection.NegotiateAsync(browser);
        using var answer = JsonDocument.Parse(await negotiate.Content.ReadAsStringAsync());
        var token = answer.RootElement.GetProperty("connectionToken").GetString()!;
        var live = new LiveSocket(await browser.OpenSocketAsync("/hubs/admin?id=" + Uri.EscapeDataString(token)));

        await live.SendAsync("{\"protocol\":\"json\",\"version\":1}");
        await live.ReceiveAsync("{}" + End);

        // Once the server answers this, the screen is in its shop's group (see LiveConnection).
        await live.SendAsync("{\"type\":1,\"invocationId\":\"ready\",\"target\":\"nothing\",\"arguments\":[]}");
        await live.ReceiveAsync("\"invocationId\":\"ready\"");
        return live;
    }

    // Reads until a message containing the text has arrived, and returns everything that came.
    public async Task<string> ReceiveAsync(string text)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var received = new StringBuilder();
        while (!received.ToString().Contains(text))
        {
            var message = await NextAsync(limit.Token);
            Assert.True(message is not null, $"The connection was closed before \"{text}\" arrived.");
            received.Append(message);
        }

        return received.ToString();
    }

    // Waits for the server to end the connection. False when it is still open after a while.
    public async Task<bool> IsClosedByServerAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            while (await NextAsync(limit.Token) is { } message)
            {
                // What SignalR sends when it closes a connection.
                if (message.Contains("\"type\":7"))
                {
                    return true;
                }
            }

            return true;
        }
        catch (WebSocketException)
        {
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public void Dispose() => socket.Dispose();

    private Task SendAsync(string message) => socket.SendAsync(
        Encoding.UTF8.GetBytes(message + End), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);

    // The next message, or null when the server closed the connection.
    private async Task<string?> NextAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer, cancellationToken);
            if (part.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, part.Count);
            if (part.EndOfMessage)
            {
                return Encoding.UTF8.GetString(message.ToArray());
            }
        }
    }
}
