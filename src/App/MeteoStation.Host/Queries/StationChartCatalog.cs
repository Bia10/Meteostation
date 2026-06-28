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

    public static IReadOnlyList<StationChartMetricView> MetricViews { get; } = Array.AsReadOnly(CreateMetricViews());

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
            ReadOnlySpan<char> candidate = metric.AsSpan().Trim();
            for (int metricIndex = 0; metricIndex < Definitions.Length; metricIndex++)
            {
                if (IsDefinitionMatch(in Definitions[metricIndex], candidate))
                {
                    definition = Definitions[metricIndex];
                    return true;
                }
            }
        }

        definition = default;
        return false;
    }

    private static bool IsDefinitionMatch(in StationChartDefinition definition, ReadOnlySpan<char> metric)
    {
        if (metric.Equals(definition.Metric, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return definition.WeatherMetric switch
        {
            WeatherMetric.TemperatureC => metric.Equals("temperature_c", StringComparison.OrdinalIgnoreCase),
            WeatherMetric.HumidityPercent => metric.Equals("humidity_percent", StringComparison.OrdinalIgnoreCase),
            WeatherMetric.PressureHPa => metric.Equals("pressure_hpa", StringComparison.OrdinalIgnoreCase),
            WeatherMetric.GasScorePercent => metric.Equals("gas_score", StringComparison.OrdinalIgnoreCase)
                || metric.Equals("iaq", StringComparison.OrdinalIgnoreCase),
            WeatherMetric.DewPointC => metric.Equals("dew", StringComparison.OrdinalIgnoreCase)
                || metric.Equals("dewpoint", StringComparison.OrdinalIgnoreCase)
                || metric.Equals("dew_point", StringComparison.OrdinalIgnoreCase),
            WeatherMetric.VaporPressureDeficitHPa => metric.Equals(
                "vapor_pressure_deficit",
                StringComparison.OrdinalIgnoreCase
            ) || metric.Equals("vapor_pressure_deficit_hpa", StringComparison.OrdinalIgnoreCase),
            WeatherMetric.ApparentTemperatureC => metric.Equals(
                "apparent_temperature",
                StringComparison.OrdinalIgnoreCase
            ),
            WeatherMetric.EstimatedIaqIndex => metric.Equals("estimated_iaq", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }
}
