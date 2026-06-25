using System.Net;
using MeteoStation.Configuration;
using MeteoStation.Host;
using Microsoft.AspNetCore.Http;

namespace MeteoStation.Host.Tests;

public class MeteoStationManagementAccessTests
{
    [Test]
    public async Task IsPrivateNetworkClient_ShouldAcceptOnlyPrivateAndLoopbackAddresses(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(MeteoStationManagementAccess.IsPrivateNetworkClient(IPAddress.Parse("127.0.0.1"))).IsTrue();
        await Assert.That(MeteoStationManagementAccess.IsPrivateNetworkClient(IPAddress.Parse("10.1.2.3"))).IsTrue();
        await Assert.That(MeteoStationManagementAccess.IsPrivateNetworkClient(IPAddress.Parse("172.16.0.10"))).IsTrue();
        await Assert
            .That(MeteoStationManagementAccess.IsPrivateNetworkClient(IPAddress.Parse("192.168.1.10")))
            .IsTrue();
        await Assert.That(MeteoStationManagementAccess.IsPrivateNetworkClient(IPAddress.Parse("fd00::1"))).IsTrue();
        await Assert.That(MeteoStationManagementAccess.IsPrivateNetworkClient(IPAddress.Parse("8.8.8.8"))).IsFalse();
        await Assert
            .That(MeteoStationManagementAccess.IsPrivateNetworkClient(IPAddress.Parse("2001:4860:4860::8888")))
            .IsFalse();
        await Assert.That(MeteoStationManagementAccess.IsPrivateNetworkClient(null)).IsFalse();
    }

    [Test]
    public async Task IsManagementRequest_ShouldClassifySettingsAndAdapterReconnect(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(IsManagementRequest(HttpMethods.Get, "/settings")).IsTrue();
        await Assert.That(IsManagementRequest(HttpMethods.Post, "/settings")).IsTrue();
        await Assert.That(IsManagementRequest(HttpMethods.Post, "/adapters/abc/reconnect")).IsTrue();
        await Assert.That(IsManagementRequest(HttpMethods.Get, "/adapters/abc/reconnect")).IsFalse();
        await Assert.That(IsManagementRequest(HttpMethods.Get, "/live/dashboard/frame")).IsFalse();
        await Assert.That(IsManagementRequest(HttpMethods.Get, "/site.css")).IsFalse();
    }

    [Test]
    public async Task CanAccessManagement_ShouldAllowPrivateDirectManagementRequests(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var context = CreateContext(HttpMethods.Post, "/settings", "192.168.1.24");

        await Assert.That(MeteoStationManagementAccess.CanAccessManagement(context, new SecurityOptions())).IsTrue();
    }

    [Test]
    public async Task CanAccessManagement_ShouldRejectPublicDirectManagementRequests(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var context = CreateContext(HttpMethods.Post, "/settings", "203.0.113.24");

        await Assert.That(MeteoStationManagementAccess.CanAccessManagement(context, new SecurityOptions())).IsFalse();
    }

    [Test]
    public async Task CanAccessManagement_ShouldRejectPrivateProxyWithUnprocessedForwardedHeaders(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var context = CreateContext(HttpMethods.Post, "/settings", "172.18.0.2");
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.24";
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        await Assert.That(MeteoStationManagementAccess.CanAccessManagement(context, new SecurityOptions())).IsFalse();
    }

    [Test]
    public async Task CanAccessManagement_ShouldHonorExplicitPublicManagementOptIn(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var context = CreateContext(HttpMethods.Post, "/settings", "203.0.113.24");
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.24";

        await Assert
            .That(
                MeteoStationManagementAccess.CanAccessManagement(
                    context,
                    new SecurityOptions { AllowPublicManagement = true }
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task CanAccessManagement_ShouldAllowPublicLiveRequests(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var context = CreateContext(HttpMethods.Get, "/live/dashboard/frame", "203.0.113.24");

        await Assert.That(MeteoStationManagementAccess.CanAccessManagement(context, new SecurityOptions())).IsTrue();
    }

    private static bool IsManagementRequest(string method, string path)
    {
        var context = CreateContext(method, path, "127.0.0.1");
        return MeteoStationManagementAccess.IsManagementRequest(context.Request);
    }

    private static DefaultHttpContext CreateContext(string method, string path, string remoteIpAddress)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIpAddress);
        return context;
    }
}
