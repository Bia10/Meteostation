using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Queries;

internal readonly record struct StationChartDefinition(
    WeatherMetric WeatherMetric,
    string Metric,
    string Label,
    string Tone
);

internal static class StationChartCatalog
{
    private const string DefaultMetric = "temperature";

    private static readonly StationChartDefinition[] Definitions =
    [
        new(WeatherMetric.TemperatureC, "temperature", "Temperature", "heat"),
        new(WeatherMetric.HumidityPercent, "humidity", "Humidity", "water"),
        new(WeatherMetric.PressureHPa, "pressure", "Pressure", "sky"),
        new(WeatherMetric.GasScorePercent, "gas_score_percent", "Gas Score", "leaf"),
        new(WeatherMetric.DewPointC, "dew_point_c", "Dew Point", "violet"),
        new(WeatherMetric.VaporPressureDeficitHPa, "vpd", "VPD", "rose"),
        new(WeatherMetric.ApparentTemperatureC, "apparent_temperature_c", "Apparent Temperature", "amber"),
        new(WeatherMetric.EstimatedIaqIndex, "estimated_iaq_index", "Estimated IAQ", "mint"),
    ];

    public static StationChartMetricView[] MetricViews { get; } = CreateMetricViews();

    private static StationChartMetricView[] CreateMetricViews()
    {
        var metrics = new StationChartMetricView[Definitions.Length];
        for (int metricIndex = 0; metricIndex < Definitions.Length; metricIndex++)
        {
            metrics[metricIndex] = new StationChartMetricView(
                Definitions[metricIndex].Metric,
                Definitions[metricIndex].Label
            );
        }

        return metrics;
    }

    public static string NormalizeMetric(string? metric)
    {
        if (TryGetDefinition(metric, out var definition))
        {
            return definition.Metric;
        }

        return DefaultMetric;
    }

    public static StationChartDefinition ResolveDefinition(string? metric)
    {
        if (TryGetDefinition(metric, out var definition))
        {
            return definition;
        }

        return Definitions[0];
    }

    private static bool TryGetDefinition(string? metric, out StationChartDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(metric))
        {
            for (int metricIndex = 0; metricIndex < Definitions.Length; metricIndex++)
            {
                if (string.Equals(Definitions[metricIndex].Metric, metric, StringComparison.OrdinalIgnoreCase))
                {
                    definition = Definitions[metricIndex];
                    return true;
                }
            }
        }

        definition = default;
        return false;
    }
}
