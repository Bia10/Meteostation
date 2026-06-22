using MeteoStation.Abstractions.Acquisition;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class StatusEndpoints
{
    public static IEndpointRouteBuilder MapStatusEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/status",
            async (
                MeteoStationOptions options,
                IMeteoStationSettings settings,
                IReadingStore readings,
                IStatusStore statuses,
                AdapterFleetService fleet,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                await settings.InitializeAsync(ct);
                var effectiveOptions = fleet.GetEffectiveOptions(settings.Current.ApplyTo(options));
                var topology = await DashboardQuery.LoadAsync(effectiveOptions, readings, statuses, fleet, ct);
                var adapterViews = new AdapterStatusView[topology.Adapters.Length];
                int sensorCount = 0;
                for (int i = 0; i < topology.Adapters.Length; i++)
                {
                    adapterViews[i] = new AdapterStatusView(
                        topology.Adapters[i].Name,
                        topology.Adapters[i].Serial,
                        topology.Adapters[i].IsConnected,
                        topology.Adapters[i].HardwareState,
                        topology.Adapters[i].HardwareLabel,
                        topology.Adapters[i].HardwareMessage,
                        topology.Adapters[i].Sensors.Length,
                        topology.Adapters[i].I2cFrequencyKHz,
                        topology.Adapters[i].ActiveI2cFrequencyKHz,
                        topology.Adapters[i].ReconnectState,
                        topology.Adapters[i].ReconnectLabel,
                        topology.Adapters[i].ReconnectRequestedAtUtc,
                        topology.Adapters[i].ReconnectCompletedAtUtc,
                        topology.Adapters[i].ReconnectMessage
                    );
                    sensorCount += topology.Adapters[i].Sensors.Length;
                }

                var sensorViews = new DashboardSensorView[sensorCount];
                int sensorViewIndex = 0;
                for (int adapterIndex = 0; adapterIndex < topology.Adapters.Length; adapterIndex++)
                {
                    var sensors = topology.Adapters[adapterIndex].Sensors;
                    for (int sensorIndex = 0; sensorIndex < sensors.Length; sensorIndex++)
                    {
                        sensorViews[sensorViewIndex++] = sensors[sensorIndex];
                    }
                }

                context.Response.ContentType = "text/html; charset=utf-8";
                await Status
                    .Create(
                        new StatusView(
                            topology.GeneratedAtUtc,
                            topology.TextGlowEnabled,
                            "Host running",
                            sensorViews,
                            adapterViews
                        )
                    )
                    .RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }
}
