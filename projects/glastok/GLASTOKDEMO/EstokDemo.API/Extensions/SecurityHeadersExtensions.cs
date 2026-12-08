using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace EstokDemo.API.Extensions;

/// <summary>
/// Defense-in-depth: emit baseline security headers on every API response.
/// Caddy/Nginx layer also sets these in production, but if the request hits
/// Kestrel directly (debug, internal LAN, alternate ingress, misconfigured proxy)
/// these headers must still be present. Headers applied here are conservative
/// and appropriate for a JSON API (no inline scripts, no framing).
/// </summary>
public static class SecurityHeadersExtensions
{
    public static IApplicationBuilder UseApiSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;

            // OnStarting ensures headers are appended just before flush, so middleware
            // further down the pipeline (e.g. exception handler) cannot accidentally
            // strip them via Response.Clear().
            context.Response.OnStarting(() =>
            {
                if (!headers.ContainsKey("X-Content-Type-Options"))
                    headers["X-Content-Type-Options"] = "nosniff";

                if (!headers.ContainsKey("X-Frame-Options"))
                    headers["X-Frame-Options"] = "DENY";

                if (!headers.ContainsKey("Referrer-Policy"))
                    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

                if (!headers.ContainsKey("Permissions-Policy"))
                    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";

                // CSP for a JSON API: this app does not serve HTML — disallow everything.
                // The Blazor host page is served by a separate origin behind Caddy and
                // gets its own CSP there.
                if (!headers.ContainsKey("Content-Security-Policy"))
                    headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";

                // Strip server fingerprint headers if they leaked through.
                headers.Remove("Server");
                headers.Remove("X-Powered-By");

                return Task.CompletedTask;
            });

            await next();
        });
    }
}
