using System.Buffers;
using System.Globalization;
using System.Net;
using Bia.ValueBuffers;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Meterology;

namespace MeteoStation.Host.Endpoints;

public static class ChartEndpoints
{
    public static IEndpointRouteBuilder MapChartEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/charts/{metric}.svg", HandleChartAsync);
        return endpoints;
    }

    private static async Task HandleChartAsync(
        string metric,
        string? stationId,
        string? range,
        string? timeAmount,
        string? timeUnit,
        string? scale,
        string? yMin,
        string? yMax,
        MeteoStationOptions options,
        IReadingStore readings,
        HttpContext context,
        CancellationToken cancellationToken
    )
    {
        if (!SvgChartRenderer.TryNormalizeMetric(metric, out string normalizedMetric))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Unsupported chart metric.", cancellationToken);
            return;
        }

        stationId = string.IsNullOrWhiteSpace(stationId) ? GetDefaultStationId(options) : stationId.Trim();

        DateTimeOffset to = DateTimeOffset.UtcNow;
        ChartTimeRangeSelection timeRange = ChartTimeRange.Normalize(range, timeAmount, timeUnit);
        DateTimeOffset from = to - timeRange.Span;

        var rows = await readings.QueryAsync(
            stationId,
            from,
            to,
            ChartTimeRange.GetChartQueryLimit(timeRange),
            cancellationToken
        );
        string svg = SvgChartRenderer.Render(
            normalizedMetric,
            rows,
            timeRange.Label,
            ChartScale.Normalize(scale, yMin, yMax),
            from,
            to
        );

        context.Response.Headers.CacheControl = "no-store, no-cache";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers.Expires = "0";
        await Results.Text(svg, "image/svg+xml").ExecuteAsync(context);
    }

    private static string? GetDefaultStationId(MeteoStationOptions options)
    {
        for (int adapterIndex = 0; adapterIndex < options.Adapters.Length; adapterIndex++)
        {
            var sensors = options.Adapters[adapterIndex].Sensors;
            if (sensors.Length > 0)
            {
                return sensors[0].StationId;
            }
        }

        return null;
    }
}

internal static class SvgChartRenderer
{
    private const int ChartWidth = 1200;
    private const int ChartHeight = 520;
    private const int PlotLeft = 110;
    private const int PlotTop = 96;
    private const int PlotRight = ChartWidth - 76;
    private const int PlotBottom = ChartHeight - 82;
    private const int PlotClipPadding = 8;
    private const int TargetTimeTickIntervals = 4;
    private const int MaxTimeTickCount = 6;
    private const int MaxRenderedPoints = 1800;
    private static readonly long[] TimeTickSteps =
    [
        TimeSpan.TicksPerSecond,
        TimeSpan.TicksPerSecond * 5,
        TimeSpan.TicksPerSecond * 10,
        TimeSpan.TicksPerSecond * 15,
        TimeSpan.TicksPerSecond * 30,
        TimeSpan.TicksPerMinute,
        TimeSpan.TicksPerMinute * 2,
        TimeSpan.TicksPerMinute * 5,
        TimeSpan.TicksPerMinute * 10,
        TimeSpan.TicksPerMinute * 15,
        TimeSpan.TicksPerMinute * 30,
        TimeSpan.TicksPerHour,
        TimeSpan.TicksPerHour * 2,
        TimeSpan.TicksPerHour * 3,
        TimeSpan.TicksPerHour * 6,
        TimeSpan.TicksPerHour * 12,
        TimeSpan.TicksPerDay,
        TimeSpan.TicksPerDay * 2,
        TimeSpan.TicksPerDay * 7,
    ];

    private readonly record struct AxisSpec(
        double BucketSize,
        double TickStep,
        double? Floor = null,
        double? Ceiling = null
    );

    public static string Render(
        string metric,
        ProcessedWeatherReading[] rows,
        string rangeLabel,
        ChartScaleSelection scale,
        DateTimeOffset? axisStartUtc = null,
        DateTimeOffset? axisEndUtc = null
    )
    {
        string metricLower = TryNormalizeMetric(metric, out string normalizedMetric) ? normalizedMetric : "temperature";
        var details = GetMetricDetails(metricLower);
        ChartScaleSelection normalizedScale = ChartScale.Normalize(
            scale.Mode,
            ToQueryValue(scale.Minimum),
            ToQueryValue(scale.Maximum)
        );

        if (rows.Length == 0)
            return RenderEmptyChart(ChartWidth, ChartHeight, details.DisplayName, rangeLabel);

        int sampleCapacity = Math.Min(rows.Length, MaxRenderedPoints + 2);
        double[]? rentedValues = null;
        long[]? rentedTimestamps = null;
        Span<double> values =
            sampleCapacity <= 1024
                ? stackalloc double[sampleCapacity]
                : (rentedValues = ArrayPool<double>.Shared.Rent(sampleCapacity)).AsSpan(0, sampleCapacity);
        Span<long> timestamps =
            sampleCapacity <= 1024
                ? stackalloc long[sampleCapacity]
                : (rentedTimestamps = ArrayPool<long>.Shared.Rent(sampleCapacity)).AsSpan(0, sampleCapacity);

        try
        {
            int valueCount = CollectSamples(metricLower, rows, values, timestamps);

            if (valueCount == 0)
                return RenderEmptyChart(ChartWidth, ChartHeight, details.DisplayName, rangeLabel);

            SortByTimestamp(timestamps, values, valueCount);

            (double min, double max) = CalculateValueRange(values, valueCount);

            CalculateAxis(
                metricLower,
                min,
                max,
                normalizedScale,
                out double axisMin,
                out double axisMax,
                out double tickStep
            );

            long firstTimestamp = ResolveAxisTimestamp(axisStartUtc, timestamps[0]);
            long lastTimestamp = ResolveAxisTimestamp(axisEndUtc, timestamps[valueCount - 1]);
            if (lastTimestamp <= firstTimestamp)
            {
                firstTimestamp = timestamps[0];
                lastTimestamp = timestamps[valueCount - 1];
            }

            string pointMarkup = BuildPointMarkup(
                values,
                timestamps,
                valueCount,
                firstTimestamp,
                lastTimestamp,
                axisMin,
                axisMax,
                out double firstX,
                out double lastX,
                out double lastY
            );
            double currentVal = values[valueCount - 1];
            return RenderPopulatedChart(
                metricLower,
                details,
                rangeLabel,
                min,
                max,
                currentVal,
                firstTimestamp,
                lastTimestamp,
                pointMarkup,
                firstX,
                lastX,
                lastY,
                axisMin,
                axisMax,
                tickStep,
                normalizedScale.Mode
            );
        }
        finally
        {
            if (rentedValues is not null)
            {
                ArrayPool<double>.Shared.Return(rentedValues);
            }

            if (rentedTimestamps is not null)
            {
                ArrayPool<long>.Shared.Return(rentedTimestamps);
            }
        }
    }

    public static string Render(string metric, ProcessedWeatherReading[] rows, string rangeLabel) =>
        Render(metric, rows, rangeLabel, ChartScale.Normalize(null, null, null));

    private static string? ToQueryValue(double? value) =>
        value is double concreteValue ? ChartScale.FormatQueryValue(concreteValue) : null;

    private static long ResolveAxisTimestamp(DateTimeOffset? timestamp, long fallbackUtcTicks) =>
        timestamp?.UtcTicks ?? fallbackUtcTicks;

    internal static bool TryNormalizeMetric(string? metric, out string normalizedMetric)
    {
        normalizedMetric = string.Empty;
        if (string.IsNullOrWhiteSpace(metric))
        {
            return false;
        }

        string candidate = metric.Trim().ToLowerInvariant();
        if (!IsSupportedMetric(candidate))
        {
            return false;
        }

        normalizedMetric = candidate;
        return true;
    }

    private static bool IsSupportedMetric(string metric) =>
        metric switch
        {
            "temperature"
            or "temperature_c"
            or "humidity"
            or "humidity_percent"
            or "pressure"
            or "pressure_hpa"
            or "gas"
            or "gas_resistance"
            or "gas_resistance_ohms"
            or "pressure_trend"
            or "pressuretrend"
            or "pressure_trend_hpa_1h"
            or "relative_humidity_ratio"
            or "dew"
            or "dewpoint"
            or "dew_point"
            or "dew_point_c"
            or "frost"
            or "frost_point"
            or "frost_point_c"
            or "wet_bulb"
            or "wet_bulb_temperature"
            or "wet_bulb_temperature_c"
            or "dew_point_depression"
            or "dew_point_depression_c"
            or "saturation_vapor_pressure"
            or "saturation_vapor_pressure_hpa"
            or "saturation_vapor_pressure_over_ice"
            or "saturation_vapor_pressure_over_ice_hpa"
            or "vapor_pressure"
            or "actual_vapor_pressure"
            or "actual_vapor_pressure_hpa"
            or "vpd"
            or "vapor_pressure_deficit"
            or "vapor_pressure_deficit_hpa"
            or "absolute_humidity"
            or "absolutehumidity"
            or "absolute_humidity_g_m3"
            or "mixing_ratio"
            or "mixing_ratio_g_kg"
            or "saturation_mixing_ratio"
            or "saturation_mixing_ratio_g_kg"
            or "specific_humidity"
            or "specific_humidity_g_kg"
            or "dry_air_partial_pressure"
            or "dry_air_partial_pressure_hpa"
            or "dry_air_density"
            or "dry_air_density_kg_m3"
            or "moist_air_density"
            or "moist_air_density_kg_m3"
            or "virtual_temperature"
            or "virtual_temperature_c"
            or "potential_temperature"
            or "potential_temperature_k"
            or "virtual_potential_temperature"
            or "virtual_potential_temperature_k"
            or "equivalent_potential_temperature"
            or "equivalent_potential_temperature_k"
            or "wet_bulb_potential_temperature"
            or "wet_bulb_potential_temperature_k"
            or "specific_enthalpy"
            or "specific_enthalpy_kj_kg"
            or "sensible_enthalpy"
            or "sensible_enthalpy_kj_kg"
            or "latent_enthalpy"
            or "latent_enthalpy_kj_kg"
            or "sensible_heat_fraction"
            or "latent_heat_fraction"
            or "moist_air_heat_capacity"
            or "moist_air_specific_heat_j_kg_k"
            or "moist_air_gas_constant"
            or "moist_air_specific_gas_constant_j_kg_k"
            or "heat_capacity_ratio"
            or "speed_of_sound"
            or "speed_of_sound_mps"
            or "dynamic_viscosity"
            or "dynamic_viscosity_pa_s"
            or "kinematic_viscosity"
            or "kinematic_viscosity_m2_s"
            or "thermal_conductivity"
            or "thermal_conductivity_w_m_k"
            or "thermal_diffusivity"
            or "thermal_diffusivity_m2_s"
            or "prandtl_number"
            or "total_molar_density"
            or "total_molar_density_mol_m3"
            or "water_vapor_molar_density"
            or "water_vapor_molar_density_mol_m3"
            or "water_vapor_molecules"
            or "water_vapor_molecules_m3"
            or "dry_air_mole_fraction"
            or "water_vapor_mole_fraction"
            or "mean_molar_mass"
            or "mean_molar_mass_g_mol"
            or "oxygen_partial_pressure"
            or "oxygen_partial_pressure_hpa"
            or "lcl"
            or "lifted_condensation_level"
            or "lifted_condensation_level_m"
            or "pressure_altitude"
            or "pressure_altitude_m"
            or "density_altitude"
            or "density_altitude_m"
            or "relative_air_density"
            or "relative_air_density_percent"
            or "sea_level_pressure"
            or "sea_level_pressure_hpa"
            or "vertical_speed"
            or "vertical_speed_mps"
            or "moist_static_energy"
            or "moist_static_energy_kj_kg"
            or "radio_refractivity"
            or "radio_refractivity_n"
            or "refractive_index"
            or "heat_index"
            or "heat_index_c"
            or "humidex"
            or "humidex_c"
            or "apparent_temperature"
            or "apparent_temperature_c"
            or "cloud_base"
            or "cloud_base_estimate"
            or "cloud_base_estimate_m"
            or "humidifier_control_error"
            or "humidifier_control_error_percent"
            or "dehumidifier_control_error"
            or "dehumidifier_control_error_percent"
            or "condensation_risk"
            or "condensation_risk_percent"
            or "gas_score"
            or "iaq"
            or "gas_score_percent"
            or "estimated_iaq"
            or "estimated_iaq_index"
            or "humidity_compensated_gas_score"
            or "humidity_compensated_gas_score_percent"
            or "gas_load"
            or "gas_load_percent"
            or "estimated_eco2"
            or "estimated_eco2_ppm"
            or "estimated_bvoc"
            or "estimated_bvoc_ppm"
            or "gas_conductance"
            or "gas_conductance_micro_siemens"
            or "gas_baseline_ratio"
            or "log_gas_resistance"
            or "log10_gas_resistance"
            or "gas_baseline_log_delta"
            or "gas_baseline_log10_delta"
            or "boiling_point"
            or "boiling_point_c" => true,
            _ => false,
        };

    private static int CollectSamples(
        string metricLower,
        ProcessedWeatherReading[] rows,
        Span<double> values,
        Span<long> timestamps
    )
    {
        int stride = Math.Max(1, (int)Math.Ceiling((double)rows.Length / MaxRenderedPoints));
        int valueCount = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            if (stride > 1 && i != 0 && i != rows.Length - 1 && i % stride != 0)
            {
                continue;
            }

            if (!TryResolveMetricValue(metricLower, in rows[i], out double value) || !double.IsFinite(value))
            {
                continue;
            }

            values[valueCount] = value;
            timestamps[valueCount] = rows[i].ObservedAtUtc.UtcTicks;
            valueCount++;
        }

        return valueCount;
    }

    private static (double Min, double Max) CalculateValueRange(Span<double> values, int valueCount)
    {
        double min = values[0];
        double max = values[0];
        for (int i = 1; i < valueCount; i++)
        {
            if (values[i] < min)
                min = values[i];
            if (values[i] > max)
                max = values[i];
        }

        return (min, max);
    }

    private static string BuildPointMarkup(
        Span<double> values,
        Span<long> timestamps,
        int valueCount,
        long firstTimestamp,
        long lastTimestamp,
        double axisMin,
        double axisMax,
        out double firstX,
        out double lastX,
        out double lastY
    )
    {
        Span<char> initialBuffer = stackalloc char[1024];
        var points = new ValueStringBuilder(initialBuffer);
        points.EnsureCapacity(valueCount * 16);
        firstX = 0.0;
        lastX = 0.0;
        lastY = 0.0;

        try
        {
            for (int i = 0; i < valueCount; i++)
            {
                double x = CalculateX(i, valueCount, timestamps[i], firstTimestamp, lastTimestamp, PlotLeft, PlotRight);
                double y = CalculateY(values[i], axisMin, axisMax, PlotTop, PlotBottom);
                if (i > 0)
                {
                    points.Append(' ');
                }

                if (i == 0)
                {
                    firstX = x;
                }

                lastX = x;
                lastY = y;
                AppendCoordinate(ref points, x);
                points.Append(',');
                AppendCoordinate(ref points, y);
            }

            return points.ToString();
        }
        catch
        {
            points.Dispose();
            throw;
        }
    }

    private static void AppendCoordinate(ref ValueStringBuilder builder, double value) =>
        builder.Append(value, "0.0", CultureInfo.InvariantCulture);

    private static string RenderPopulatedChart(
        string metricLower,
        (string DisplayName, string Unit, string ColorStart, string ColorEnd) details,
        string rangeLabel,
        double min,
        double max,
        double currentVal,
        long firstTimestamp,
        long lastTimestamp,
        string pointMarkup,
        double firstX,
        double lastX,
        double lastY,
        double axisMin,
        double axisMax,
        double tickStep,
        string scaleMode
    )
    {
        string axisMarkup = RenderAxisMarkup(PlotLeft, PlotTop, PlotRight, PlotBottom, axisMin, axisMax, tickStep);
        string timeAxisMarkup = RenderTimeAxisMarkup(
            PlotLeft,
            PlotTop,
            PlotRight,
            PlotBottom,
            firstTimestamp,
            lastTimestamp
        );
        string chartId = string.Create(
            CultureInfo.InvariantCulture,
            $"{metricLower}-{firstTimestamp:x}-{lastTimestamp:x}"
        );
        string safeDisplayName = WebUtility.HtmlEncode(details.DisplayName);
        string safeRangeLabel = WebUtility.HtmlEncode(rangeLabel);
        string safeUnit = WebUtility.HtmlEncode(details.Unit);
        string currentText = FormatValue(currentVal, details.Unit);
        string axisMinText = FormatValue(axisMin, details.Unit);
        string axisMaxText = FormatValue(axisMax, details.Unit);
        string scaleText = ChartScale.GetDisplayName(scaleMode);
        int innerWidth = ChartWidth - 1;
        int innerHeight = ChartHeight - 1;
        int timeAxisLabelY = ChartHeight - 16;
        int unitLabelY = PlotTop - 18;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="{ChartWidth}" height="{ChartHeight}" viewBox="0 0 {ChartWidth} {ChartHeight}" role="img">
            <title>{safeDisplayName} chart</title>
            <desc>{safeDisplayName} readings for the selected {safeRangeLabel} range with labeled time and value axes.</desc>
            <defs>
              <linearGradient id="lineGrad-{chartId}" x1="0%" y1="0%" x2="100%" y2="0%">
                <stop offset="0%" stop-color="{details.ColorStart}" />
                <stop offset="100%" stop-color="{details.ColorEnd}" />
              </linearGradient>
              <linearGradient id="areaGrad-{chartId}" x1="0%" y1="0%" x2="0%" y2="100%">
                <stop offset="0%" stop-color="{details.ColorStart}" stop-opacity="0.12" />
                <stop offset="100%" stop-color="{details.ColorStart}" stop-opacity="0.00" />
              </linearGradient>
              <clipPath id="plotClip-{chartId}">
                <rect x="{PlotLeft - PlotClipPadding}" y="{PlotTop - PlotClipPadding}" width="{PlotRight - PlotLeft + (PlotClipPadding * 2)}" height="{PlotBottom - PlotTop + (PlotClipPadding * 2)}" />
              </clipPath>
            </defs>

            <rect x="0" y="0" width="{ChartWidth}" height="{ChartHeight}" fill="#101218" rx="8" ry="8"/>
            <rect x="0.5" y="0.5" width="{innerWidth}" height="{innerHeight}" fill="none" stroke="rgba(148, 163, 184, 0.22)" stroke-width="1" rx="8" ry="8"/>

            <text x="{PlotLeft}" y="42" font-family="system-ui, sans-serif" font-size="26" font-weight="700" fill="#f8fafc">{safeDisplayName}</text>
            <text x="{PlotLeft}" y="72" font-family="system-ui, sans-serif" font-size="17" font-weight="500" fill="#94a3b8">Last {safeRangeLabel} · current {currentText} · {scaleText} scale {axisMinText}-{axisMaxText}</text>
            <text x="{PlotLeft}" y="{timeAxisLabelY}" font-family="system-ui, sans-serif" font-size="16" font-weight="700" fill="#94a3b8">Time (UTC)</text>
            <text x="{PlotLeft
                - 74}" y="{unitLabelY}" font-family="system-ui, sans-serif" font-size="16" font-weight="700" fill="#94a3b8">{safeUnit}</text>

            {axisMarkup}
            {timeAxisMarkup}
            <line x1="{PlotLeft}" y1="{PlotBottom}" x2="{PlotRight}" y2="{PlotBottom}" stroke="rgba(148, 163, 184, 0.44)" stroke-width="1.5" />
            <line x1="{PlotLeft}" y1="{PlotTop}" x2="{PlotLeft}" y2="{PlotBottom}" stroke="rgba(148, 163, 184, 0.44)" stroke-width="1.5" />

            <g clip-path="url(#plotClip-{chartId})">
              <polygon points="{pointMarkup} {lastX:0.0},{PlotBottom:0.0} {firstX:0.0},{PlotBottom:0.0}" fill="url(#areaGrad-{chartId})" />
              <polyline points="{pointMarkup}" fill="none" stroke="url(#lineGrad-{chartId})" stroke-width="3.2" stroke-linejoin="round" stroke-linecap="round" vector-effect="non-scaling-stroke" />
            </g>
            <circle cx="{lastX:0.0}" cy="{lastY:0.0}" r="5.4" fill="#101218" stroke="{details.ColorEnd}" stroke-width="2.6" />
            </svg>
            """
        );
    }

    private static string RenderEmptyChart(int width, int height, string displayName, string rangeLabel)
    {
        string safeDisplayName = WebUtility.HtmlEncode(displayName);
        string safeRangeLabel = WebUtility.HtmlEncode(rangeLabel);
        int innerWidth = width - 1;
        int innerHeight = height - 1;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}" role="img">
            <title>{safeDisplayName} chart</title>
            <rect x="0" y="0" width="{width}" height="{height}" fill="#101218" rx="8" ry="8"/>
            <rect x="0.5" y="0.5" width="{innerWidth}" height="{innerHeight}" fill="none" stroke="rgba(148, 163, 184, 0.22)" stroke-width="1" rx="8" ry="8"/>
            <text x="42" y="56" fill="#f8fafc" font-family="system-ui, sans-serif" font-size="26" font-weight="700">{safeDisplayName}</text>
            <text x="42" y="90" fill="#94a3b8" font-family="system-ui, sans-serif" font-size="17">No readings for the selected {safeRangeLabel} range.</text>
            </svg>
            """
        );
    }

    private static void SortByTimestamp(Span<long> timestamps, Span<double> values, int valueCount)
    {
        for (int i = 1; i < valueCount; i++)
        {
            long timestamp = timestamps[i];
            double value = values[i];
            int j = i - 1;
            while (j >= 0 && timestamps[j] > timestamp)
            {
                timestamps[j + 1] = timestamps[j];
                values[j + 1] = values[j];
                j--;
            }

            timestamps[j + 1] = timestamp;
            values[j + 1] = value;
        }
    }

    private static double CalculateX(
        int index,
        int valueCount,
        long timestamp,
        long firstTimestamp,
        long lastTimestamp,
        int plotLeft,
        int plotRight
    )
    {
        if (valueCount == 1)
            return (plotLeft + plotRight) / 2.0;

        double plotWidth = plotRight - plotLeft;
        if (lastTimestamp == firstTimestamp)
            return plotLeft + ((double)index / (valueCount - 1)) * plotWidth;

        return plotLeft + ((double)(timestamp - firstTimestamp) / (lastTimestamp - firstTimestamp)) * plotWidth;
    }

    private static double CalculateY(double value, double axisMin, double axisMax, int plotTop, int plotBottom)
    {
        double y = plotBottom - ((value - axisMin) / (axisMax - axisMin)) * (plotBottom - plotTop);
        return Math.Clamp(y, plotTop, plotBottom);
    }

    private static void CalculateAxis(
        string metricLower,
        double min,
        double max,
        ChartScaleSelection scale,
        out double axisMin,
        out double axisMax,
        out double tickStep
    )
    {
        if (scale.Mode == ChartScale.Custom && scale.Minimum is double minimum && scale.Maximum is double maximum)
        {
            CalculateCustomAxis(minimum, maximum, out axisMin, out axisMax, out tickStep);
            return;
        }

        if (scale.Mode == ChartScale.Auto)
        {
            CalculateDynamicAxis(min, max, out axisMin, out axisMax, out tickStep);
            return;
        }

        if (TryGetAxisSpec(metricLower, out var spec))
        {
            CalculateStableAxis(min, max, spec, out axisMin, out axisMax, out tickStep);
            return;
        }

        CalculateDynamicAxis(min, max, out axisMin, out axisMax, out tickStep);
    }

    private static void CalculateCustomAxis(
        double minimum,
        double maximum,
        out double axisMin,
        out double axisMax,
        out double tickStep
    )
    {
        axisMin = minimum;
        axisMax = maximum;
        tickStep = NiceNumber((axisMax - axisMin) / 4.0, round: true);
    }

    private static void CalculateStableAxis(
        double min,
        double max,
        AxisSpec spec,
        out double axisMin,
        out double axisMax,
        out double tickStep
    )
    {
        tickStep = spec.TickStep;
        axisMin = spec.Floor ?? Math.Floor(min / spec.BucketSize) * spec.BucketSize;
        axisMax = spec.Ceiling ?? Math.Ceiling(max / spec.BucketSize) * spec.BucketSize;

        if (spec.Floor is double floor && min < floor)
        {
            axisMin = Math.Floor(min / spec.BucketSize) * spec.BucketSize;
        }

        if (spec.Ceiling is double ceiling && max > ceiling)
        {
            axisMax = Math.Ceiling(max / spec.BucketSize) * spec.BucketSize;
        }

        if (axisMin > min)
        {
            axisMin -= spec.BucketSize;
        }

        if (axisMax < max)
        {
            axisMax += spec.BucketSize;
        }

        if (Math.Abs(axisMax - axisMin) < spec.TickStep)
        {
            axisMax = axisMin + Math.Max(spec.BucketSize, spec.TickStep);
        }
    }

    private static void CalculateDynamicAxis(
        double min,
        double max,
        out double axisMin,
        out double axisMax,
        out double tickStep
    )
    {
        if (Math.Abs(max - min) < 0.0001)
        {
            double padding = Math.Max(Math.Abs(min) * 0.02, 1.0);
            min -= padding;
            max += padding;
        }

        double range = NiceNumber(max - min, round: false);
        tickStep = NiceNumber(range / 4.0, round: true);
        axisMin = Math.Floor(min / tickStep) * tickStep;
        axisMax = Math.Ceiling(max / tickStep) * tickStep;

        if (Math.Abs(axisMax - axisMin) < 0.0001)
        {
            axisMax = axisMin + tickStep;
        }
    }

    private static bool TryGetAxisSpec(string metricLower, out AxisSpec spec)
    {
        spec = metricLower switch
        {
            "temperature" or "temperature_c" => new AxisSpec(5.0, 1.0),
            "dew" or "dewpoint" or "dew_point" or "dew_point_c" => new AxisSpec(5.0, 1.0),
            "frost" or "frost_point" or "frost_point_c" => new AxisSpec(5.0, 1.0),
            "wet_bulb" or "wet_bulb_temperature" or "wet_bulb_temperature_c" => new AxisSpec(5.0, 1.0),
            "heat_index" or "heat_index_c" => new AxisSpec(5.0, 1.0),
            "humidex" or "humidex_c" => new AxisSpec(5.0, 1.0),
            "apparent_temperature" or "apparent_temperature_c" => new AxisSpec(5.0, 1.0),
            "pressure" or "pressure_hpa" or "sea_level_pressure" or "sea_level_pressure_hpa" => new AxisSpec(10.0, 2.0),
            "pressure_trend" or "pressuretrend" or "pressure_trend_hpa_1h" => new AxisSpec(2.0, 0.5),
            "humidity" or "humidity_percent" or "relative_humidity_ratio" => new AxisSpec(100.0, 25.0, 0.0, 100.0),
            "gas_score" or "gas_score_percent" => new AxisSpec(100.0, 25.0, 0.0, 100.0),
            "humidity_compensated_gas_score" or "humidity_compensated_gas_score_percent" => new AxisSpec(
                100.0,
                25.0,
                0.0,
                100.0
            ),
            "gas_load" or "gas_load_percent" => new AxisSpec(100.0, 25.0, 0.0, 100.0),
            "condensation_risk" or "condensation_risk_percent" => new AxisSpec(100.0, 25.0, 0.0, 100.0),
            "relative_air_density" or "relative_air_density_percent" => new AxisSpec(100.0, 25.0, 0.0, 100.0),
            "estimated_iaq" or "estimated_iaq_index" => new AxisSpec(500.0, 100.0, 0.0, 500.0),
            "estimated_eco2" or "estimated_eco2_ppm" => new AxisSpec(500.0, 100.0, 0.0),
            "estimated_bvoc" or "estimated_bvoc_ppm" => new AxisSpec(1.0, 0.2, 0.0),
            "vpd" or "vapor_pressure_deficit" or "vapor_pressure_deficit_hpa" => new AxisSpec(1.0, 0.2, 0.0),
            "actual_vapor_pressure" or "actual_vapor_pressure_hpa" => new AxisSpec(10.0, 2.0, 0.0),
            "saturation_vapor_pressure" or "saturation_vapor_pressure_hpa" => new AxisSpec(10.0, 2.0, 0.0),
            "absolute_humidity" or "absolutehumidity" or "absolute_humidity_g_m3" => new AxisSpec(10.0, 2.0, 0.0),
            _ => default,
        };

        return spec.BucketSize > 0.0 && spec.TickStep > 0.0;
    }

    private static double NiceNumber(double value, bool round)
    {
        if (value <= 0.0 || !double.IsFinite(value))
            return 1.0;

        double exponent = Math.Floor(Math.Log10(value));
        double fraction = value / Math.Pow(10.0, exponent);
        double niceFraction;
        if (round)
        {
            niceFraction = fraction switch
            {
                < 1.5 => 1.0,
                < 3.0 => 2.0,
                < 7.0 => 5.0,
                _ => 10.0,
            };
        }
        else
        {
            niceFraction = fraction switch
            {
                <= 1.0 => 1.0,
                <= 2.0 => 2.0,
                <= 5.0 => 5.0,
                _ => 10.0,
            };
        }

        return niceFraction * Math.Pow(10.0, exponent);
    }

    private static string RenderAxisMarkup(
        int plotLeft,
        int plotTop,
        int plotRight,
        int plotBottom,
        double axisMin,
        double axisMax,
        double tickStep
    )
    {
        Span<char> initialBuffer = stackalloc char[1024];
        var axisMarkup = new ValueStringBuilder(initialBuffer);
        Span<char> tickBuffer = stackalloc char[32];
        int tickGuard = 0;

        try
        {
            for (double tick = axisMin; tick <= axisMax + (tickStep * 0.5) && tickGuard < 12; tick += tickStep)
            {
                double y = CalculateY(tick, axisMin, axisMax, plotTop, plotBottom);
                double labelY = y + 4.0;

                axisMarkup.Append("<line x1=\"");
                AppendInteger(ref axisMarkup, plotLeft, tickBuffer);
                axisMarkup.Append("\" y1=\"");
                AppendCoordinate(ref axisMarkup, y);
                axisMarkup.Append("\" x2=\"");
                AppendInteger(ref axisMarkup, plotRight, tickBuffer);
                axisMarkup.Append("\" y2=\"");
                AppendCoordinate(ref axisMarkup, y);
                axisMarkup.Append(
                    "\" stroke=\"rgba(148, 163, 184, 0.14)\" stroke-width=\"1.25\" stroke-dasharray=\"4 6\" />\n"
                );

                axisMarkup.Append("<text x=\"");
                AppendInteger(ref axisMarkup, plotLeft - 14, tickBuffer);
                axisMarkup.Append("\" y=\"");
                AppendCoordinate(ref axisMarkup, labelY);
                axisMarkup.Append(
                    "\" font-family=\"system-ui, sans-serif\" font-size=\"15\" fill=\"#94a3b8\" text-anchor=\"end\">"
                );
                AppendTick(ref axisMarkup, tick, tickStep, tickBuffer);
                axisMarkup.Append("</text>\n");
                tickGuard++;
            }

            return axisMarkup.ToString();
        }
        catch
        {
            axisMarkup.Dispose();
            throw;
        }
    }

    private static string RenderTimeAxisMarkup(
        int plotLeft,
        int plotTop,
        int plotRight,
        int plotBottom,
        long firstTimestamp,
        long lastTimestamp
    )
    {
        long axisSpanTicks = lastTimestamp - firstTimestamp;
        if (axisSpanTicks <= 0)
        {
            return string.Empty;
        }

        long stepTicks = ChooseTimeTickStep(axisSpanTicks);
        DateTime startUtc = new(firstTimestamp, DateTimeKind.Utc);
        DateTime endUtc = new(lastTimestamp, DateTimeKind.Utc);
        DateTime firstTickUtc = AlignFirstTimeTick(startUtc, stepTicks);
        int tickCount = CountTimeTicks(firstTickUtc, endUtc, stepTicks);

        while (tickCount > MaxTimeTickCount && TryGetNextTimeTickStep(stepTicks, out long nextStepTicks))
        {
            stepTicks = nextStepTicks;
            firstTickUtc = AlignFirstTimeTick(startUtc, stepTicks);
            tickCount = CountTimeTicks(firstTickUtc, endUtc, stepTicks);
        }

        if (tickCount == 0)
        {
            firstTickUtc = new DateTime(firstTimestamp + (axisSpanTicks / 2), DateTimeKind.Utc);
            stepTicks = axisSpanTicks;
            tickCount = 1;
        }

        Span<char> initialBuffer = stackalloc char[1536];
        var axisMarkup = new ValueStringBuilder(initialBuffer);
        Span<char> tickBuffer = stackalloc char[32];
        int timeTickY = plotBottom + 22;
        int tickGuard = 0;

        try
        {
            for (
                DateTime tickUtc = firstTickUtc;
                tickUtc <= endUtc && tickGuard < tickCount && tickGuard < MaxTimeTickCount;
                tickUtc = tickUtc.AddTicks(stepTicks)
            )
            {
                long tickTicks = tickUtc.Ticks;
                double x = CalculateX(0, 2, tickTicks, firstTimestamp, lastTimestamp, plotLeft, plotRight);
                string label = FormatTimeTickLabel(tickUtc, axisSpanTicks, stepTicks);
                string anchor =
                    x <= plotLeft + 1.0 ? "start"
                    : x >= plotRight - 1.0 ? "end"
                    : "middle";

                axisMarkup.Append("<line x1=\"");
                AppendCoordinate(ref axisMarkup, x);
                axisMarkup.Append("\" y1=\"");
                AppendInteger(ref axisMarkup, plotTop, tickBuffer);
                axisMarkup.Append("\" x2=\"");
                AppendCoordinate(ref axisMarkup, x);
                axisMarkup.Append("\" y2=\"");
                AppendInteger(ref axisMarkup, plotBottom, tickBuffer);
                axisMarkup.Append(
                    "\" stroke=\"rgba(148, 163, 184, 0.08)\" stroke-width=\"1\" stroke-dasharray=\"3 8\" />\n"
                );

                axisMarkup.Append("<line x1=\"");
                AppendCoordinate(ref axisMarkup, x);
                axisMarkup.Append("\" y1=\"");
                AppendInteger(ref axisMarkup, plotBottom, tickBuffer);
                axisMarkup.Append("\" x2=\"");
                AppendCoordinate(ref axisMarkup, x);
                axisMarkup.Append("\" y2=\"");
                AppendInteger(ref axisMarkup, plotBottom + 6, tickBuffer);
                axisMarkup.Append("\" stroke=\"rgba(148, 163, 184, 0.36)\" stroke-width=\"1.25\" />\n");

                axisMarkup.Append("<text x=\"");
                AppendCoordinate(ref axisMarkup, x);
                axisMarkup.Append("\" y=\"");
                AppendInteger(ref axisMarkup, timeTickY, tickBuffer);
                axisMarkup.Append(
                    "\" font-family=\"system-ui, sans-serif\" font-size=\"14\" fill=\"#94a3b8\" text-anchor=\""
                );
                axisMarkup.Append(anchor);
                axisMarkup.Append("\">");
                axisMarkup.Append(label);
                axisMarkup.Append("</text>\n");
                tickGuard++;
            }

            return axisMarkup.ToString();
        }
        catch
        {
            axisMarkup.Dispose();
            throw;
        }
    }

    private static long ChooseTimeTickStep(long axisSpanTicks)
    {
        double rawStep = (double)axisSpanTicks / TargetTimeTickIntervals;
        for (int i = 0; i < TimeTickSteps.Length; i++)
        {
            if (TimeTickSteps[i] >= rawStep)
            {
                return TimeTickSteps[i];
            }
        }

        return TimeTickSteps[^1];
    }

    private static bool TryGetNextTimeTickStep(long currentStepTicks, out long nextStepTicks)
    {
        for (int i = 0; i < TimeTickSteps.Length - 1; i++)
        {
            if (TimeTickSteps[i] == currentStepTicks)
            {
                nextStepTicks = TimeTickSteps[i + 1];
                return true;
            }
        }

        nextStepTicks = 0;
        return false;
    }

    private static DateTime AlignFirstTimeTick(DateTime startUtc, long stepTicks)
    {
        if (stepTicks >= TimeSpan.TicksPerDay)
        {
            DateTime nextDate = startUtc.TimeOfDay == TimeSpan.Zero ? startUtc.Date : startUtc.Date.AddDays(1);
            return nextDate;
        }

        DateTime dayStart = startUtc.Date;
        long ticksSinceDayStart = startUtc.Ticks - dayStart.Ticks;
        long tickIndex = (ticksSinceDayStart + stepTicks - 1) / stepTicks;
        return dayStart.AddTicks(tickIndex * stepTicks);
    }

    private static int CountTimeTicks(DateTime firstTickUtc, DateTime endUtc, long stepTicks)
    {
        int count = 0;
        for (
            DateTime tickUtc = firstTickUtc;
            tickUtc <= endUtc && count <= MaxTimeTickCount + 1;
            tickUtc = tickUtc.AddTicks(stepTicks)
        )
        {
            count++;
        }

        return count;
    }

    private static string FormatTimeTickLabel(DateTime utc, long axisSpanTicks, long stepTicks)
    {
        string format = (axisSpanTicks, stepTicks) switch
        {
            (< TimeSpan.TicksPerMinute * 10, _) => "HH:mm:ss",
            (< TimeSpan.TicksPerHour * 12, < TimeSpan.TicksPerMinute) => "HH:mm:ss",
            (>= TimeSpan.TicksPerDay * 2, _) => "MMM d",
            (>= TimeSpan.TicksPerHour * 12, _) => "MMM d HH:mm",
            _ => "HH:mm",
        };

        return utc.ToString(format, CultureInfo.InvariantCulture);
    }

    private static void AppendInteger(ref ValueStringBuilder builder, int value, Span<char> buffer)
    {
        if (value.TryFormat(buffer, out int charsWritten, provider: CultureInfo.InvariantCulture))
        {
            builder.Append(buffer[..charsWritten]);
            return;
        }

        builder.Append(value, "0", CultureInfo.InvariantCulture);
    }

    private static void AppendTick(ref ValueStringBuilder builder, double value, double tickStep, Span<char> buffer)
    {
        string format = Math.Abs(tickStep) switch
        {
            >= 10.0 => "0",
            >= 1.0 => "0.#",
            >= 0.1 => "0.#",
            >= 0.01 => "0.##",
            _ => "0.###",
        };

        if (value.TryFormat(buffer, out int charsWritten, format, CultureInfo.InvariantCulture))
        {
            builder.Append(buffer[..charsWritten]);
            return;
        }

        builder.Append(value, format, CultureInfo.InvariantCulture);
    }

    private static string FormatValue(double value, string unit) =>
        string.Create(CultureInfo.InvariantCulture, $"{value:0.##}{unit}");

    private static (string DisplayName, string Unit, string ColorStart, string ColorEnd) GetMetricDetails(
        string metricLower
    )
    {
        return metricLower switch
        {
            "temperature" or "temperature_c" => ("Temperature", "°C", "#ff6b6b", "#ffbc00"),
            "humidity" or "humidity_percent" => ("Humidity", "%", "#38ef7d", "#11998e"),
            "pressure" or "pressure_hpa" => ("Pressure", "hPa", "#00c6ff", "#0072ff"),
            "dew" or "dewpoint" or "dew_point" or "dew_point_c" => ("Dew Point", "°C", "#a8c0ff", "#3f2b96"),
            "vpd" or "vapor_pressure_deficit" or "vapor_pressure_deficit_hpa" => (
                "Vapor Pressure Deficit",
                "hPa",
                "#ff007f",
                "#7f00ff"
            ),
            "sea_level_pressure" or "sea_level_pressure_hpa" => ("Sea Level Pressure", "hPa", "#00f2fe", "#4facfe"),
            "gas" or "gas_resistance" or "gas_resistance_ohms" => ("Gas Resistance", "Ω", "#f5576c", "#f093fb"),
            "gas_score" or "gas_score_percent" => ("Gas Score", "%", "#8fd3f4", "#84fab0"),
            "estimated_iaq" or "estimated_iaq_index" => ("Estimated IAQ", " Index", "#e0c3fc", "#8ec5fc"),
            "humidity_compensated_gas_score" or "humidity_compensated_gas_score_percent" => (
                "Compensated Gas Score",
                "%",
                "#f093fb",
                "#f5576c"
            ),
            "gas_load" or "gas_load_percent" => ("Gas Load", "%", "#4facfe", "#00f2fe"),
            "estimated_eco2" or "estimated_eco2_ppm" => ("Estimated eCO2", " ppm", "#2af598", "#009efd"),
            "estimated_bvoc" or "estimated_bvoc_ppm" => ("Estimated bVOC", " ppm", "#fbc2eb", "#a6c1ee"),
            "heat_index" or "heat_index_c" => ("Heat Index", "°C", "#fad0c4", "#ffd1ff"),
            "apparent_temperature" or "apparent_temperature_c" => ("Apparent Temperature", "°C", "#ffd1ff", "#fad0c4"),
            "cloud_base" or "cloud_base_estimate" or "cloud_base_estimate_m" => (
                "Cloud Base Estimate",
                "m",
                "#f093fb",
                "#f5576c"
            ),
            "condensation_risk" or "condensation_risk_percent" => ("Condensation Risk", "%", "#ff0844", "#ffb199"),
            "speed_of_sound" or "speed_of_sound_mps" => ("Speed of Sound", " m/s", "#84fab0", "#8fd3f4"),
            _ => (
                System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(metricLower.Replace("_", " ")),
                "",
                "#00f2fe",
                "#4facfe"
            ),
        };
    }

    private static bool TryResolveMetricValue(string metric, in ProcessedWeatherReading row, out double value)
    {
        switch (metric)
        {
            case "temperature":
            case "temperature_c":
                value = row.TemperatureC;
                return row.HasTemperature;
            case "humidity":
            case "humidity_percent":
                value = row.HumidityPercent;
                return row.HasHumidity;
            case "pressure":
            case "pressure_hpa":
                value = row.PressureHPa;
                return row.HasPressure;
            case "gas":
            case "gas_resistance":
            case "gas_resistance_ohms":
                value = row.GasResistanceOhms;
                return row.HasGasResistance;
            case "pressure_trend":
            case "pressuretrend":
            case "pressure_trend_hpa_1h":
                value = row.PressureTrendHPa1h ?? 0.0;
                return row.PressureTrendHPa1h is not null;
        }

        var meterology = row.CalculateMeterology();

        double? derivedValue = metric switch
        {
            "relative_humidity_ratio" => meterology.RelativeHumidityRatio,
            "dew" or "dewpoint" or "dew_point" or "dew_point_c" => meterology.DewPointC,
            "frost" or "frost_point" or "frost_point_c" => meterology.FrostPointC,
            "wet_bulb" or "wet_bulb_temperature" or "wet_bulb_temperature_c" => meterology.WetBulbTemperatureC,
            "dew_point_depression" or "dew_point_depression_c" => meterology.DewPointDepressionC,
            "saturation_vapor_pressure" or "saturation_vapor_pressure_hpa" => meterology.SaturationVaporPressureHPa,
            "saturation_vapor_pressure_over_ice" or "saturation_vapor_pressure_over_ice_hpa" =>
                meterology.SaturationVaporPressureOverIceHPa,
            "vapor_pressure" or "actual_vapor_pressure" or "actual_vapor_pressure_hpa" =>
                meterology.ActualVaporPressureHPa,
            "vpd" or "vapor_pressure_deficit" or "vapor_pressure_deficit_hpa" => meterology.VaporPressureDeficitHPa,
            "absolute_humidity" or "absolutehumidity" or "absolute_humidity_g_m3" => meterology.AbsoluteHumidityGM3,
            "mixing_ratio" or "mixing_ratio_g_kg" => meterology.MixingRatioGKg,
            "saturation_mixing_ratio" or "saturation_mixing_ratio_g_kg" => meterology.SaturationMixingRatioGKg,
            "specific_humidity" or "specific_humidity_g_kg" => meterology.SpecificHumidityGKg,
            "dry_air_partial_pressure" or "dry_air_partial_pressure_hpa" => meterology.DryAirPartialPressureHPa,
            "dry_air_density" or "dry_air_density_kg_m3" => meterology.DryAirDensityKgM3,
            "moist_air_density" or "moist_air_density_kg_m3" => meterology.MoistAirDensityKgM3,
            "virtual_temperature" or "virtual_temperature_c" => meterology.VirtualTemperatureC,
            "potential_temperature" or "potential_temperature_k" => meterology.PotentialTemperatureK,
            "virtual_potential_temperature" or "virtual_potential_temperature_k" =>
                meterology.VirtualPotentialTemperatureK,
            "equivalent_potential_temperature" or "equivalent_potential_temperature_k" =>
                meterology.EquivalentPotentialTemperatureK,
            "wet_bulb_potential_temperature" or "wet_bulb_potential_temperature_k" =>
                meterology.WetBulbPotentialTemperatureK,
            "specific_enthalpy" or "specific_enthalpy_kj_kg" => meterology.SpecificEnthalpyKJKg,
            "sensible_enthalpy" or "sensible_enthalpy_kj_kg" => meterology.SensibleEnthalpyKJKg,
            "latent_enthalpy" or "latent_enthalpy_kj_kg" => meterology.LatentEnthalpyKJKg,
            "sensible_heat_fraction" => meterology.SensibleHeatFraction,
            "latent_heat_fraction" => meterology.LatentHeatFraction,
            "moist_air_heat_capacity" or "moist_air_specific_heat_j_kg_k" => meterology.MoistAirSpecificHeatJPerKgK,
            "moist_air_gas_constant" or "moist_air_specific_gas_constant_j_kg_k" =>
                meterology.MoistAirSpecificGasConstantJPerKgK,
            "heat_capacity_ratio" => meterology.HeatCapacityRatio,
            "speed_of_sound" or "speed_of_sound_mps" => meterology.SpeedOfSoundMps,
            "dynamic_viscosity" or "dynamic_viscosity_pa_s" => meterology.DynamicViscosityPaS,
            "kinematic_viscosity" or "kinematic_viscosity_m2_s" => meterology.KinematicViscosityM2S,
            "thermal_conductivity" or "thermal_conductivity_w_m_k" => meterology.ThermalConductivityWPerMK,
            "thermal_diffusivity" or "thermal_diffusivity_m2_s" => meterology.ThermalDiffusivityM2S,
            "prandtl_number" => meterology.PrandtlNumber,
            "total_molar_density" or "total_molar_density_mol_m3" => meterology.TotalMolarDensityMolM3,
            "water_vapor_molar_density" or "water_vapor_molar_density_mol_m3" => meterology.WaterVaporMolarDensityMolM3,
            "water_vapor_molecules" or "water_vapor_molecules_m3" => meterology.WaterVaporMoleculesPerM3,
            "dry_air_mole_fraction" => meterology.DryAirMoleFraction,
            "water_vapor_mole_fraction" => meterology.WaterVaporMoleFraction,
            "mean_molar_mass" or "mean_molar_mass_g_mol" => meterology.MeanMolarMassGPerMol,
            "oxygen_partial_pressure" or "oxygen_partial_pressure_hpa" => meterology.OxygenPartialPressureHPa,
            "lcl" or "lifted_condensation_level" or "lifted_condensation_level_m" =>
                meterology.LiftedCondensationLevelM,
            "pressure_altitude" or "pressure_altitude_m" => meterology.PressureAltitudeM,
            "density_altitude" or "density_altitude_m" => meterology.DensityAltitudeM,
            "relative_air_density" or "relative_air_density_percent" => meterology.RelativeAirDensityPercent,
            "sea_level_pressure" or "sea_level_pressure_hpa" => !row.HasPressure
            || row.Endpoint.ElevationM is not double elevationM
            || meterology.VirtualTemperatureC is not double virtualTemperatureC
                ? null
                : MeterologyCalculator.CalculateSeaLevelPressureHPa(row.PressureHPa, elevationM, virtualTemperatureC),
            "vertical_speed" or "vertical_speed_mps" => !row.HasPressure
            || row.PressureTrendHPa1h is not double pressureTrendHPa1h
            || meterology.VirtualTemperatureC is not double verticalTemperatureC
                ? null
                : MeterologyCalculator.CalculateVerticalSpeedMps(
                    pressureTrendHPa1h,
                    row.PressureHPa,
                    verticalTemperatureC
                ),
            "moist_static_energy" or "moist_static_energy_kj_kg" => !row.HasTemperature
            || row.Endpoint.ElevationM is not double moistStaticEnergyElevationM
            || meterology.SpecificHumidityGKg is not double specificHumidityGKg
                ? null
                : MeterologyCalculator.CalculateMoistStaticEnergyKJKg(
                    row.TemperatureC,
                    specificHumidityGKg,
                    moistStaticEnergyElevationM
                ),
            "radio_refractivity" or "radio_refractivity_n" => meterology.RadioRefractivityN,
            "refractive_index" => meterology.RefractiveIndex,
            "heat_index" or "heat_index_c" => meterology.HeatIndexC,
            "humidex" or "humidex_c" => meterology.HumidexC,
            "apparent_temperature" or "apparent_temperature_c" => meterology.ApparentTemperatureC,
            "cloud_base" or "cloud_base_estimate" or "cloud_base_estimate_m" => meterology.CloudBaseEstimateM,
            "humidifier_control_error" or "humidifier_control_error_percent" =>
                meterology.HumidifierControlErrorPercent,
            "dehumidifier_control_error" or "dehumidifier_control_error_percent" =>
                meterology.DehumidifierControlErrorPercent,
            "condensation_risk" or "condensation_risk_percent" => meterology.CondensationRiskPercent,
            "gas_score" or "iaq" or "gas_score_percent" => meterology.GasScorePercent,
            "estimated_iaq" or "estimated_iaq_index" => meterology.EstimatedIaqIndex,
            "humidity_compensated_gas_score" or "humidity_compensated_gas_score_percent" =>
                meterology.HumidityCompensatedGasScorePercent,
            "gas_load" or "gas_load_percent" => meterology.GasLoadPercent,
            "estimated_eco2" or "estimated_eco2_ppm" => meterology.EstimatedEco2Ppm,
            "estimated_bvoc" or "estimated_bvoc_ppm" => meterology.EstimatedBvocPpm,
            "gas_conductance" or "gas_conductance_micro_siemens" => meterology.GasConductanceMicroSiemens,
            "gas_baseline_ratio" => meterology.GasBaselineRatio,
            "log_gas_resistance" or "log10_gas_resistance" => meterology.Log10GasResistance,
            "gas_baseline_log_delta" or "gas_baseline_log10_delta" => meterology.GasBaselineLog10Delta,
            "boiling_point" or "boiling_point_c" => meterology.BoilingPointC,
            _ => row.HasTemperature ? row.TemperatureC : null,
        };

        if (derivedValue is null)
        {
            value = 0.0;
            return false;
        }

        value = derivedValue.Value;
        return true;
    }
}
