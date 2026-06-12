using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Queries;

public static class DashboardQuery
{
    public static async ValueTask<DashboardView> LoadAsync(
        MeteoStationOptions options,
        IReadingStore readings,
        IAlertStore alerts,
        CancellationToken cancellationToken
    )
    {
        var latest = await readings.GetLatestForAllStationsAsync(cancellationToken);
        var recentAlerts = await alerts.GetRecentAsync(20, cancellationToken);

        var stationViews = new StationLatestView[latest.Length];
        for (int i = 0; i < latest.Length; i++)
        {
            stationViews[i] = ViewMapping.ToView(in latest[i]);
        }

        var alertViews = new AlertView[recentAlerts.Length];
        for (int i = 0; i < recentAlerts.Length; i++)
        {
            alertViews[i] = ViewMapping.ToView(recentAlerts[i]);
        }

        int configuredSensors = 0;
        foreach (var adapter in options.Adapters)
        {
            configuredSensors += adapter.Sensors.Length;
        }

        return new DashboardView(
            DateTimeOffset.UtcNow,
            options.Adapters.Length,
            configuredSensors,
            latest.Length,
            stationViews,
            alertViews
        );
    }
}
