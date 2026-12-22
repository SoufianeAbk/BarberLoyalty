namespace BarberLoyalty.Site;

// What every answer tells the browser: everything comes from this website, no other website may
// show it inside its own page, and a link to elsewhere does not say which page it came from.
public static class SecurityHeaders
{
    public static void UseSecurityHeaders(this WebApplication app)
    {
        var development = app.Environment.IsDevelopment();
        // Visual Studio and "dotnet watch" connect from other ports on a developer's computer.
        var policy = string.Join(
            "; ",
            "default-src 'self'",
            "script-src 'self'" + (development ? " http://localhost:*" : ""),
            "connect-src 'self'" + (development ? " http://localhost:* ws://localhost:* wss://localhost:*" : ""),
            "img-src 'self' data:",
            "object-src 'none'",
            "base-uri 'self'",
            "form-action 'self'",
            "frame-ancestors 'none'");

        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = policy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            return next(context);
        });
    }
}
