using MeteoStation.Host;
using Microsoft.AspNetCore.Http;

namespace MeteoStation.Host.Tests;

public class MeteoStationSecurityHeadersTests
{
    [Test]
    public async Task Apply_ShouldBlockScriptsWhileAllowingLiveFramePrimitives(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var headers = new HeaderDictionary();

        MeteoStationSecurityHeaders.Apply(headers);

        string contentSecurityPolicy = headers["Content-Security-Policy"].ToString();
        await Assert.That(contentSecurityPolicy).Contains("script-src 'none'");
        await Assert.That(contentSecurityPolicy).Contains("style-src 'self' 'unsafe-inline'");
        await Assert.That(contentSecurityPolicy).Contains("frame-ancestors 'self'");
        await Assert.That(contentSecurityPolicy).Contains("frame-src 'self' about:");
        await Assert.That(contentSecurityPolicy).Contains("form-action 'self'");
        await Assert.That(headers["X-Frame-Options"].ToString()).IsEqualTo("SAMEORIGIN");
        await Assert.That(headers["X-Content-Type-Options"].ToString()).IsEqualTo("nosniff");
        await Assert.That(headers["Referrer-Policy"].ToString()).IsEqualTo("strict-origin-when-cross-origin");
        await Assert.That(headers["Permissions-Policy"].ToString()).Contains("usb=()");
    }
}
