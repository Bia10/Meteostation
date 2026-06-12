using System.Buffers;
using System.Globalization;
using Bia.ValueBuffers;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;

namespace MeteoStation.Host.Endpoints;

public static class ChartEndpoints
{
    public static IEndpointRouteBuilder MapChartEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/charts/{metric}.svg", (RequestDelegate)HandleChartAsync);
        return endpoints;
    }

    private static async Task HandleChartAsync(HttpContext context)
    {
        string metric =
            Convert.ToString(context.Request.RouteValues["metric"], CultureInfo.InvariantCulture) ?? "temperature";
        string? stationId = context.Request.Query.TryGetValue("stationId", out var stationValues)
            ? stationValues.ToString()
            : null;

        var options = context.RequestServices.GetRequiredService<MeteoStationOptions>();
        if (string.IsNullOrWhiteSpace(stationId))
        {
            stationId = options.Adapters.FirstOrDefault()?.Sensors.FirstOrDefault()?.StationId;
        }

        DateTimeOffset to = DateTimeOffset.UtcNow;
        DateTimeOffset from = to - TimeSpan.FromHours(24);

        var readings = context.RequestServices.GetRequiredService<IReadingStore>();
        var rows = await readings.QueryAsync(stationId, from, to, 200, context.RequestAborted);
        string svg = SvgChartRenderer.Render(metric, rows);

        await Results.Text(svg, "image/svg+xml").ExecuteAsync(context);
    }
}

internal static class SvgChartRenderer
{
    public static string Render(string metric, MeteoStation.Abstractions.Telemetry.ProcessedWeatherReading[] rows)
    {
        const int width = 720;
        const int height = 240;

        if (rows.Length == 0)
        {
            return $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\"><text x=\"20\" y=\"40\">No data</text></svg>";
        }

        double[]? rented = null;
        Span<double> values =
            rows.Length <= 1024
                ? stackalloc double[rows.Length]
                : (rented = ArrayPool<double>.Shared.Rent(rows.Length)).AsSpan(0, rows.Length);

        try
        {
            string metricLower = metric.ToLowerInvariant();
            for (int i = 0; i < rows.Length; i++)
            {
                values[i] = metricLower switch
                {
                    "humidity" => rows[i].HumidityPercent,
                    "pressure" => rows[i].PressureHPa,
                    "gas" => rows[i].GasResistanceOhms,
                    "dew" or "dewpoint" or "dew_point" or "dew_point_c" => rows[i].DewPointC,
                    "absolute_humidity" or "absolutehumidity" or "absolute_humidity_g_m3" => rows[
                        i
                    ].AbsoluteHumidityGM3,
                    "gas_score" or "iaq" or "gas_score_percent" => rows[i].GasScorePercent,
                    "pressure_trend" or "pressuretrend" or "pressure_trend_hpa_1h" => rows[i].PressureTrendHPa1h ?? 0.0,
                    _ => rows[i].TemperatureC,
                };
            }

            double min = values[0];
            double max = values[0];
            for (int i = 1; i < values.Length; i++)
            {
                if (values[i] < min)
                    min = values[i];
                if (values[i] > max)
                    max = values[i];
            }

            if (Math.Abs(max - min) < 0.0001)
            {
                max = min + 1;
            }

            Span<char> initialBuffer = stackalloc char[512];
            using var points = new ValueStringBuilder(initialBuffer);
            for (int i = 0; i < values.Length; i++)
            {
                double x = 20 + ((double)i / Math.Max(1, values.Length - 1)) * (width - 40);
                double y = height - 20 - ((values[i] - min) / (max - min)) * (height - 40);
                if (i > 0)
                {
                    points.Append(' ');
                }

                points.Append(x, "0.0", CultureInfo.InvariantCulture);
                points.Append(',');
                points.Append(y, "0.0", CultureInfo.InvariantCulture);
            }

            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}" role="img">
                <title>{metric} chart</title>
                <rect x="0" y="0" width="{width}" height="{height}" fill="white"/>
                <text x="20" y="20" font-family="sans-serif" font-size="14">{metric} last 24h</text>
                <polyline points="{points.WrittenSpan}" fill="none" stroke="black" stroke-width="2"/>
                <text x="20" y="{height
                    - 6}" font-family="sans-serif" font-size="12">min {min:0.##} / max {max:0.##}</text>
                </svg>
                """;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<double>.Shared.Return(rented);
            }
        }
    }
}
