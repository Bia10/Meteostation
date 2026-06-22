using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host;

namespace MeteoStation.Host.Tests;

public class MeteoFormatterTests
{
    [Test]
    public async Task FormatHostDateTime_ShouldConvertUtcInstantToProvidedZone(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        TimeZoneInfo displayTimeZone = TimeZoneInfo.CreateCustomTimeZone(
            "Display +02",
            TimeSpan.FromHours(2),
            "Display +02",
            "Display +02"
        );
        var observedAtUtc = new DateTimeOffset(2026, 6, 21, 12, 13, 14, TimeSpan.Zero);

        string formatted = MeteoFormatter.FormatHostDateTime(observedAtUtc, displayTimeZone);
        string compact = MeteoFormatter.FormatHostTime(observedAtUtc, displayTimeZone);

        await Assert.That(formatted).IsEqualTo("2026-06-21 14:13:14 UTC+02:00");
        await Assert.That(compact).IsEqualTo("14:13:14 UTC+02:00");
    }

    [Test]
    public async Task FormatHostDateTime_ShouldUseFallbackForMissingOptionalValues(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(MeteoFormatter.FormatHostDateTime(null, "never")).IsEqualTo("never");
        await Assert.That(MeteoFormatter.FormatHostTime(null, "none")).IsEqualTo("none");
    }

    [Test]
    public async Task FormatUtcOffset_ShouldHandleUtcAndFractionalOffsets(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(MeteoFormatter.FormatUtcOffset(TimeSpan.Zero)).IsEqualTo("UTC");
        await Assert.That(MeteoFormatter.FormatUtcOffset(TimeSpan.FromHours(-3.5))).IsEqualTo("UTC-03:30");
    }

    [Test]
    public async Task DisplayNameFormatters_ShouldNormalizeConfiguredAndDiscoveredLabels(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert
            .That(MeteoFormatter.FormatAdapterDisplayName("desk-adapter-01", "FT1LWXOI"))
            .IsEqualTo("FT232H FT1LWXOI");
        await Assert
            .That(MeteoFormatter.FormatSensorDisplayName("bme680_primary", "wired-bme680-01"))
            .IsEqualTo("BME680 Primary");
        await Assert
            .That(MeteoFormatter.FormatSensorDisplayName(null, "auto-bme680-ftpma1on-76"))
            .IsEqualTo("BME680 Primary");
        await Assert
            .That(
                MeteoFormatter.FormatStationDisplayName(
                    "FT232H FTPMA1ON",
                    "FTPMA1ON",
                    "BME680 Primary",
                    "auto-bme680-ftpma1on-76"
                )
            )
            .IsEqualTo("FT232H FTPMA1ON / BME680 Primary");
    }

    [Test]
    public async Task StatusAndSeverityFormatters_ShouldExposeStableCssTokens(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(MeteoFormatter.CssForQuality(ReadingQuality.Suspicious)).IsEqualTo("quality-warn");
        await Assert.That(MeteoFormatter.CssForAlertSeverity(AlertSeverity.Critical)).IsEqualTo("critical");
        await Assert.That(MeteoFormatter.LabelForAlertSeverity(AlertSeverity.Warning)).IsEqualTo("Warning");
        await Assert.That(MeteoFormatter.CssForSensorState(SensorState.Offline)).IsEqualTo("offline");
        await Assert.That(MeteoFormatter.LabelForSensorState(SensorState.Missing)).IsEqualTo("Missing");
    }
}
