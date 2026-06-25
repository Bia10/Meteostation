using System.Net;
using MeteoStation.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MeteoStation.Host;

internal static class MeteoStationManagementAccess
{
    public static IApplicationBuilder UseMeteoStationManagementAccess(this IApplicationBuilder app) =>
        app.Use(
            static async (context, next) =>
            {
                var options = context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value;
                if (!CanAccessManagement(context, options))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "text/plain; charset=utf-8";
                    await context.Response.WriteAsync(
                        "Management endpoints are restricted to private network clients.",
                        context.RequestAborted
                    );
                    return;
                }

                await next(context);
            }
        );

    internal static bool CanAccessManagement(HttpContext context, SecurityOptions options) =>
        options.AllowPublicManagement
        || !IsManagementRequest(context.Request)
        || (
            IsPrivateNetworkClient(context.Connection.RemoteIpAddress)
            && !HasUnprocessedForwardedHeaders(context.Request)
        );

    internal static bool IsManagementRequest(HttpRequest request) =>
        request.Path.StartsWithSegments("/settings", StringComparison.OrdinalIgnoreCase)
        || (
            HttpMethods.IsPost(request.Method)
            && request.Path.StartsWithSegments("/adapters", StringComparison.OrdinalIgnoreCase)
        );

    internal static bool HasUnprocessedForwardedHeaders(HttpRequest request) =>
        request.Headers.ContainsKey("Forwarded")
        || request.Headers.ContainsKey("X-Forwarded-For")
        || request.Headers.ContainsKey("X-Forwarded-Host")
        || request.Headers.ContainsKey("X-Forwarded-Proto");

    internal static bool IsPrivateNetworkClient(IPAddress? remoteIpAddress)
    {
        if (remoteIpAddress is null)
        {
            return false;
        }

        if (remoteIpAddress.IsIPv4MappedToIPv6)
        {
            remoteIpAddress = remoteIpAddress.MapToIPv4();
        }

        if (IPAddress.IsLoopback(remoteIpAddress))
        {
            return true;
        }

        if (remoteIpAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            ReadOnlySpan<byte> bytes = remoteIpAddress.GetAddressBytes();
            return bytes[0] == 10
                || bytes[0] == 127
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254);
        }

        if (remoteIpAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            ReadOnlySpan<byte> bytes = remoteIpAddress.GetAddressBytes();
            return remoteIpAddress.IsIPv6LinkLocal || (bytes[0] & 0xfe) == 0xfc;
        }

        return false;
    }
}
