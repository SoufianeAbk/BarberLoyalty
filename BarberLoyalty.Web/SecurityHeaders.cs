namespace BarberLoyalty.Web;

// What every answer of the app tells the browser. A second line of defence: should something
// ever get into a page that does not belong there, the browser will not run it, and no other
// website can show the app inside its own page and have someone press its buttons.
public static class SecurityHeaders
{
    public static void UseSecurityHeaders(this WebApplication app)
    {
        var policy = ContentSecurityPolicy(app.Environment.IsDevelopment());

        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = policy;
            // A file is what the app says it is, never something the browser guesses.
            headers.XContentTypeOptions = "nosniff";
            // The same as frame-ancestors, for browsers that do not know that one.
            headers.XFrameOptions = "DENY";
            // Another website does not learn which page of the app a visitor came from.
            headers["Referrer-Policy"] = "same-origin";
            return next(context);
        });
    }

    // Everything comes from the app itself. The exceptions: the QR scanner runs WebAssembly,
    // the offline page carries its own style, and pictures also come from inside the stylesheet
    // of Bootstrap (data:) and from the scanner (blob:). On a developer's computer, the tools of
    // Visual Studio and "dotnet watch" connect from other ports.
    private static string ContentSecurityPolicy(bool development) => string.Join(
        "; ",
        "default-src 'self'",
        "script-src 'self' 'wasm-unsafe-eval'" + (development ? " http://localhost:*" : ""),
        "connect-src 'self'" + (development ? " http://localhost:* ws://localhost:* wss://localhost:*" : ""),
        "style-src 'self' 'unsafe-inline'",
        "img-src 'self' data: blob:",
        "object-src 'none'",
        "base-uri 'self'",
        "form-action 'self'",
        "frame-ancestors 'none'");
}
