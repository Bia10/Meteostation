using Microsoft.Extensions.Primitives;

namespace MeteoStation.Host.Endpoints;

internal static class EndpointRequestGuard
{
    public static bool RejectCrossSiteMutation(HttpContext context)
    {
        if (IsSameOriginOrNonBrowser(context.Request))
        {
            return false;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return true;
    }

    public static bool IsSameOriginOrNonBrowser(HttpRequest request)
    {
        if (request.Headers.Origin.Count > 0)
        {
            return HeaderValuesMatchRequestOrigin(request.Headers.Origin, request);
        }

        if (request.Headers.Referer.Count > 0)
        {
            return HeaderValuesMatchRequestOrigin(request.Headers.Referer, request);
        }

        return true;
    }

    private static bool HeaderValuesMatchRequestOrigin(StringValues values, HttpRequest request)
    {
        foreach (string? value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !IsRequestOrigin(uri, request))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsRequestOrigin(Uri uri, HttpRequest request) =>
        string.Equals(uri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase)
        && HostString.FromUriComponent(uri).Equals(request.Host);
}
