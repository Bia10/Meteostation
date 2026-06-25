using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace MeteoStation.Host;

internal static class MeteoStationSecurityHeaders
{
    internal const string ContentSecurityPolicy =
        "default-src 'self'; "
        + "base-uri 'self'; "
        + "connect-src 'self'; "
        + "font-src 'self'; "
        + "form-action 'self'; "
        + "frame-ancestors 'self'; "
        + "frame-src 'self' about:; "
        + "img-src 'self' data:; "
        + "object-src 'none'; "
        + "script-src 'none'; "
        + "style-src 'self' 'unsafe-inline'";

    public static IApplicationBuilder UseMeteoStationSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(
            static async (context, next) =>
            {
                Apply(context.Response.Headers);
                await next(context);
            }
        );

    internal static void Apply(IHeaderDictionary headers)
    {
        headers["Content-Security-Policy"] = ContentSecurityPolicy;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "SAMEORIGIN";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), geolocation=(), microphone=(), payment=(), serial=(), usb=()";
    }
}
