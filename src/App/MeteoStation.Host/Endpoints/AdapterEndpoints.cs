using MeteoStation.Abstractions.Acquisition;

namespace MeteoStation.Host.Endpoints;

public static class AdapterEndpoints
{
    public static IEndpointRouteBuilder MapAdapterEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
            "/adapters/{serial}/reconnect",
            (string serial, string? returnUrl, IAdapterFleetCoordinator fleet, HttpContext context) =>
            {
                if (!EndpointRequestGuard.IsSameOriginOrNonBrowser(context.Request))
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                fleet.RequestAdapterReconnect(serial);
                return Results.Redirect(SafeLocalReturnUrl(returnUrl));
            }
        );
        return endpoints;
    }

    private static string SafeLocalReturnUrl(string? returnUrl)
    {
        if (
            string.IsNullOrWhiteSpace(returnUrl)
            || returnUrl[0] != '/'
            || returnUrl.StartsWith("//", StringComparison.Ordinal)
        )
        {
            return "/";
        }

        return returnUrl;
    }
}
