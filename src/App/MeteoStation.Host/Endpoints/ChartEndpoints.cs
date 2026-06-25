using System.Buffers;
using System.Globalization;
using System.Net;
using System.Text;
using Bia.ValueBuffers;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Meteorology;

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
        string? timeScale,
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
        TimeZoneInfo displayTimeZone = TimeZoneInfo.Local;

        var rows = await readings.QueryChartAsync(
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
            to,
            displayTimeZone,
            ChartTimeScale.Normalize(timeScale)
        );

        context.Response.Headers.CacheControl = "no-store, no-cache";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers.Expires = "0";
        context.Response.ContentType = "image/svg+xml; charset=utf-8";
        await context.Response.WriteAsync(svg, cancellationToken);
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
    private const int ChartBorderInset = 1;
    private const int TimeAxisLabelBottomOffset = 16;
    private const int UnitLabelTopOffset = 18;
    private const double LatestValueRightSideClearance = 112.0;
    private const double LatestValueHorizontalOffset = 15.0;
    private const double LatestValueVerticalOffset = 13.0;
    private const double LatestValueTopClampPadding = 18.0;
    private const double LatestValueBottomClampPadding = 8.0;
    private const double LatestValueTextAverageCharWidth = 8.0;
    private const double LatestValueTextHorizontalPadding = 18.0;
    private const double LatestValueLabelMinWidth = 58.0;
    private const double LatestValueLabelMaxWidth = 132.0;
    private const double LatestValueRectHorizontalInset = 8.0;
    private const double LatestValueRectTextBaselineOffset = 17.0;
    private const int LatestValueRectHeight = 24;
    private const int LatestValueRectRadius = 6;
    private static ReadOnlySpan<long> TimeTickSteps =>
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

    private readonly record struct SpikeFilterSpec(double TriggerDelta, double NeighborDelta);

    private readonly record struct AutoAxisSpec(
        double BucketSize,
        double TickStep,
        double MinimumSpan,
        double PaddingRatio
    );

    public static string Render(
        string metric,
        ProcessedWeatherReading[] rows,
        string rangeLabel,
        ChartScaleSelection scale,
        DateTimeOffset? axisStartUtc = null,
        DateTimeOffset? axisEndUtc = null,
        TimeZoneInfo? displayTimeZone = null,
        ChartTimeScaleSelection? timeScale = null
    )
    {
        string metricLower = TryNormalizeMetric(metric, out string normalizedMetric) ? normalizedMetric : "temperature";
        TimeZoneInfo resolvedDisplayTimeZone = displayTimeZone ?? TimeZoneInfo.Local;
        var details = GetMetricDetails(metricLower);
        ChartScaleSelection normalizedScale = ChartScale.Normalize(
            scale.Mode,
            ToQueryValue(scale.Minimum),
            ToQueryValue(scale.Maximum)
        );
        ChartTimeScaleSelection normalizedTimeScale = ChartTimeScale.Normalize(timeScale?.Mode);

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
            DampenIsolatedSpikes(metricLower, values, valueCount);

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

            ResolveTimeAxis(
                timestamps,
                valueCount,
                axisStartUtc,
                axisEndUtc,
                normalizedTimeScale,
                out long firstTimestamp,
                out long lastTimestamp
            );

            string chartId = CreateChartId(metricLower, firstTimestamp, lastTimestamp);
            string seriesMarkup = BuildSeriesMarkup(
                values,
                timestamps,
                valueCount,
                firstTimestamp,
                lastTimestamp,
                axisMin,
                axisMax,
                chartId,
                details.ColorEnd,
                out double firstX,
                out double firstY,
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
                chartId,
                seriesMarkup,
                firstX,
                firstY,
                lastX,
                lastY,
                axisMin,
                axisMax,
                tickStep,
                normalizedScale.Mode,
                normalizedTimeScale.Mode,
                resolvedDisplayTimeZone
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

    private static string CreateChartId(string metricLower, long firstTimestamp, long lastTimestamp) =>
        string.Create(CultureInfo.InvariantCulture, $"{metricLower}-{firstTimestamp:x}-{lastTimestamp:x}");

    private static long ResolveAxisTimestamp(DateTimeOffset? timestamp, long fallbackUtcTicks) =>
        timestamp?.UtcTicks ?? fallbackUtcTicks;

    private static void ResolveTimeAxis(
        Span<long> timestamps,
        int valueCount,
        DateTimeOffset? requestedStartUtc,
        DateTimeOffset? requestedEndUtc,
        ChartTimeScaleSelection timeScale,
        out long firstTimestamp,
        out long lastTimestamp
    )
    {
        long requestedStart = ResolveAxisTimestamp(requestedStartUtc, timestamps[0]);
        long requestedEnd = ResolveAxisTimestamp(requestedEndUtc, timestamps[valueCount - 1]);
        if (requestedEnd <= requestedStart)
        {
            requestedStart = timestamps[0];
            requestedEnd = timestamps[valueCount - 1];
        }

        if (timeScale.Mode == ChartTimeScale.Auto)
        {
            ResolveFittedTimeAxis(
                timestamps,
                valueCount,
                requestedStart,
                requestedEnd,
                out firstTimestamp,
                out lastTimestamp
            );
            return;
        }

        firstTimestamp = requestedStart;
        lastTimestamp = requestedEnd;
        if (lastTimestamp > firstTimestamp)
        {
            return;
        }

        firstTimestamp = timestamps[0];
        lastTimestamp = timestamps[valueCount - 1];
    }

    private static void ResolveFittedTimeAxis(
        Span<long> timestamps,
        int valueCount,
        long requestedStart,
        long requestedEnd,
        out long firstTimestamp,
        out long lastTimestamp
    )
    {
        long dataStart = timestamps[0];
        long dataEnd = timestamps[valueCount - 1];
        long dataSpan = dataEnd - dataStart;
        if (dataSpan <= 0)
        {
            long requestedSpan =
                requestedEnd > requestedStart ? requestedEnd - requestedStart : TimeSpan.TicksPerMinute;
            long halfWindow = Math.Clamp(requestedSpan / 2, TimeSpan.TicksPerSecond * 30, TimeSpan.TicksPerMinute * 5);
            firstTimestamp = dataStart - halfWindow;
            lastTimestamp = dataEnd + halfWindow;
            return;
        }

        long padding = CalculateAutoTimePadding(dataSpan);
        firstTimestamp = dataStart - padding;
        lastTimestamp = dataEnd + padding;
        if (requestedEnd > requestedStart)
        {
            firstTimestamp = Math.Max(requestedStart, firstTimestamp);
            lastTimestamp = Math.Min(requestedEnd, lastTimestamp);
        }

        if (lastTimestamp > firstTimestamp)
        {
            return;
        }

        firstTimestamp = dataStart;
        lastTimestamp = dataEnd;
    }

    private static long CalculateAutoTimePadding(long dataSpanTicks)
    {
        long padding = dataSpanTicks / 20;
        return Math.Clamp(padding, TimeSpan.TicksPerSecond * 5, TimeSpan.TicksPerMinute * 15);
    }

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
            if (!IsChartableReading(metricLower, in rows[i]))
            {
                continue;
            }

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

    private static bool IsChartableReading(string metricLower, in ProcessedWeatherReading row)
    {
        if (row.Quality is ReadingQuality.Suspicious or ReadingQuality.Failed)
        {
            return false;
        }

        if (!row.IsWarmup && row.Quality is not ReadingQuality.Warmup)
        {
            return true;
        }

        return !IsWarmupSensitiveMetric(metricLower);
    }

    private static bool IsWarmupSensitiveMetric(string metricLower) =>
        metricLower switch
        {
            "gas"
            or "gas_resistance"
            or "gas_resistance_ohms"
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
            or "gas_baseline_log10_delta" => true,
            _ => false,
        };

    private static void DampenIsolatedSpikes(string metricLower, Span<double> values, int valueCount)
    {
        if (valueCount < 3 || !TryGetSpikeFilterSpec(metricLower, out var spec))
        {
            return;
        }

        for (int i = 1; i < valueCount - 1; i++)
        {
            double previous = values[i - 1];
            double current = values[i];
            double next = values[i + 1];
            double neighborDelta = Math.Abs(next - previous);
            double smallerSpikeDelta = Math.Min(Math.Abs(current - previous), Math.Abs(current - next));
            if (neighborDelta <= spec.NeighborDelta && smallerSpikeDelta >= spec.TriggerDelta)
            {
                values[i] = (previous + next) / 2.0;
            }
        }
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

    private static string BuildSeriesMarkup(
        Span<double> values,
        Span<long> timestamps,
        int valueCount,
        long firstTimestamp,
        long lastTimestamp,
        double axisMin,
        double axisMax,
        string chartId,
        string isolatedPointColor,
        out double firstX,
        out double firstY,
        out double lastX,
        out double lastY
    )
    {
        var seriesMarkup = new StringBuilder(valueCount * 32);
        firstX = 0.0;
        firstY = 0.0;
        lastX = 0.0;
        lastY = 0.0;
        bool hasFirstPoint = false;
        long gapThreshold = CalculateGapThreshold(timestamps, valueCount);
        int segmentStart = 0;

        for (int i = 1; i <= valueCount; i++)
        {
            bool isSegmentEnd = i == valueCount || timestamps[i] - timestamps[i - 1] > gapThreshold;
            if (!isSegmentEnd)
            {
                continue;
            }

            AppendSeriesSegment(
                seriesMarkup,
                values,
                timestamps,
                valueCount,
                segmentStart,
                i - 1,
                firstTimestamp,
                lastTimestamp,
                axisMin,
                axisMax,
                chartId,
                isolatedPointColor,
                ref hasFirstPoint,
                ref firstX,
                ref firstY,
                ref lastX,
                ref lastY
            );
            segmentStart = i;
        }

        return seriesMarkup.ToString();
    }

    private static void AppendSeriesSegment(
        StringBuilder seriesMarkup,
        Span<double> values,
        Span<long> timestamps,
        int valueCount,
        int start,
        int end,
        long firstTimestamp,
        long lastTimestamp,
        double axisMin,
        double axisMax,
        string chartId,
        string isolatedPointColor,
        ref bool hasFirstPoint,
        ref double firstX,
        ref double firstY,
        ref double lastX,
        ref double lastY
    )
    {
        Span<char> initialBuffer = stackalloc char[1024];
        var points = new ValueStringBuilder(initialBuffer);
        points.EnsureCapacity((end - start + 1) * 16);
        double segmentFirstX = 0.0;
        double segmentFirstY = 0.0;

        try
        {
            for (int pointIndex = start; pointIndex <= end; pointIndex++)
            {
                double x = CalculateX(
                    pointIndex,
                    valueCount,
                    timestamps[pointIndex],
                    firstTimestamp,
                    lastTimestamp,
                    PlotLeft,
                    PlotRight
                );
                double y = CalculateY(values[pointIndex], axisMin, axisMax, PlotTop, PlotBottom);
                if (pointIndex > start)
                {
                    points.Append(' ');
                }

                if (!hasFirstPoint)
                {
                    firstX = x;
                    firstY = y;
                    hasFirstPoint = true;
                }

                if (pointIndex == start)
                {
                    segmentFirstX = x;
                    segmentFirstY = y;
                }

                lastX = x;
                lastY = y;
                AppendCoordinate(ref points, x);
                points.Append(',');
                AppendCoordinate(ref points, y);
            }

            string pointMarkup = points.ToString();
            if (end > start)
            {
                seriesMarkup.Append(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"""
                          <polyline points="{pointMarkup}" fill="none" stroke="url(#lineGrad-{chartId})" stroke-width="3.2" stroke-linejoin="round" stroke-linecap="round" vector-effect="non-scaling-stroke" />

                        """
                    )
                );
                return;
            }

            seriesMarkup.Append(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"""
                      <circle cx="{segmentFirstX:0.0}" cy="{segmentFirstY:0.0}" r="3.2" fill="#101218" stroke="{isolatedPointColor}" stroke-opacity="0.72" stroke-width="2" />

                    """
                )
            );
        }
        finally
        {
            points.Dispose();
        }
    }

    private static long CalculateGapThreshold(Span<long> timestamps, int valueCount)
    {
        if (valueCount < 3)
        {
            return long.MaxValue;
        }

        long[]? rentedDeltas = null;
        Span<long> deltas =
            valueCount <= 1024
                ? stackalloc long[valueCount - 1]
                : (rentedDeltas = ArrayPool<long>.Shared.Rent(valueCount - 1)).AsSpan(0, valueCount - 1);

        try
        {
            int deltaCount = 0;
            for (int i = 1; i < valueCount; i++)
            {
                long delta = timestamps[i] - timestamps[i - 1];
                if (delta > 0)
                {
                    deltas[deltaCount] = delta;
                    deltaCount++;
                }
            }

            if (deltaCount < 2)
            {
                return long.MaxValue;
            }

            deltas[..deltaCount].Sort();
            long medianDelta = deltas[deltaCount / 2];
            if (medianDelta <= 0)
            {
                return long.MaxValue;
            }

            long adaptiveThreshold = medianDelta > long.MaxValue / 8 ? long.MaxValue : medianDelta * 8;
            return Math.Max(adaptiveThreshold, TimeSpan.TicksPerSecond * 10);
        }
        finally
        {
            if (rentedDeltas is not null)
            {
                ArrayPool<long>.Shared.Return(rentedDeltas);
            }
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
        string chartId,
        string seriesMarkup,
        double firstX,
        double firstY,
        double lastX,
        double lastY,
        double axisMin,
        double axisMax,
        double tickStep,
        string scaleMode,
        string timeScaleMode,
        TimeZoneInfo displayTimeZone
    )
    {
        string axisMarkup = RenderAxisMarkup(PlotLeft, PlotTop, PlotRight, PlotBottom, axisMin, axisMax, tickStep);
        string timeAxisMarkup = RenderTimeAxisMarkup(
            PlotLeft,
            PlotTop,
            PlotRight,
            PlotBottom,
            firstTimestamp,
            lastTimestamp,
            displayTimeZone
        );
        string timeAxisLabel = WebUtility.HtmlEncode(FormatTimeAxisLabel(displayTimeZone, lastTimestamp));
        string safeDisplayName = WebUtility.HtmlEncode(details.DisplayName);
        string safeRangeLabel = WebUtility.HtmlEncode(rangeLabel);
        string safeUnit = WebUtility.HtmlEncode(details.Unit);
        string currentText = FormatValue(currentVal, details.Unit);
        string safeCurrentText = WebUtility.HtmlEncode(currentText);
        string axisMinText = FormatValue(axisMin, details.Unit);
        string axisMaxText = FormatValue(axisMax, details.Unit);
        string scaleText = ChartScale.GetDisplayName(scaleMode);
        string timeScaleText = ChartTimeScale.GetDisplayName(timeScaleMode);
        int innerWidth = ChartWidth - ChartBorderInset;
        int innerHeight = ChartHeight - ChartBorderInset;
        int timeAxisLabelY = ChartHeight - TimeAxisLabelBottomOffset;
        int unitLabelY = PlotTop - UnitLabelTopOffset;
        bool labelOnRight = lastX <= PlotRight - LatestValueRightSideClearance;
        double latestLabelX = labelOnRight ? lastX + LatestValueHorizontalOffset : lastX - LatestValueHorizontalOffset;
        double latestLabelY = Math.Clamp(
            lastY - LatestValueVerticalOffset,
            PlotTop + LatestValueTopClampPadding,
            PlotBottom - LatestValueBottomClampPadding
        );
        double latestLabelWidth = Math.Clamp(
            (currentText.Length * LatestValueTextAverageCharWidth) + LatestValueTextHorizontalPadding,
            LatestValueLabelMinWidth,
            LatestValueLabelMaxWidth
        );
        double latestLabelRectX = labelOnRight
            ? latestLabelX - LatestValueRectHorizontalInset
            : latestLabelX + LatestValueRectHorizontalInset - latestLabelWidth;
        double latestLabelRectY = latestLabelY - LatestValueRectTextBaselineOffset;
        string latestLabelAnchor = labelOnRight ? "start" : "end";

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="{ChartWidth}" height="{ChartHeight}" viewBox="0 0 {ChartWidth} {ChartHeight}" role="img">
            <title>{safeDisplayName} chart</title>
            <desc>{safeDisplayName} readings for the selected {safeRangeLabel} range with labeled time and value axes.</desc>
            <defs>
              <linearGradient id="lineGrad-{chartId}" gradientUnits="userSpaceOnUse" x1="{PlotLeft}" y1="{PlotTop}" x2="{PlotRight}" y2="{PlotTop}">
                <stop offset="0%" stop-color="{details.ColorStart}" />
                <stop offset="100%" stop-color="{details.ColorEnd}" />
              </linearGradient>
              <clipPath id="plotClip-{chartId}">
                <rect x="{PlotLeft - PlotClipPadding}" y="{PlotTop - PlotClipPadding}" width="{PlotRight - PlotLeft + (PlotClipPadding * 2)}" height="{PlotBottom - PlotTop + (PlotClipPadding * 2)}" />
              </clipPath>
            </defs>

            <rect x="0" y="0" width="{ChartWidth}" height="{ChartHeight}" fill="#101218" rx="8" ry="8"/>
            <rect x="0.5" y="0.5" width="{innerWidth}" height="{innerHeight}" fill="none" stroke="rgba(148, 163, 184, 0.22)" stroke-width="1" rx="8" ry="8"/>

            <text x="{PlotLeft}" y="42" font-family="system-ui, sans-serif" font-size="26" font-weight="700" fill="#f8fafc">{safeDisplayName}</text>
            <text x="{PlotLeft}" y="72" font-family="system-ui, sans-serif" font-size="17" font-weight="500" fill="#94a3b8">Last {safeRangeLabel} · {timeScaleText} · current {currentText} · {scaleText} scale {axisMinText}-{axisMaxText}</text>
            <text x="{PlotLeft}" y="{timeAxisLabelY}" font-family="system-ui, sans-serif" font-size="16" font-weight="700" fill="#94a3b8">{timeAxisLabel}</text>
            <text x="{PlotLeft
                - 74}" y="{unitLabelY}" font-family="system-ui, sans-serif" font-size="16" font-weight="700" fill="#94a3b8">{safeUnit}</text>

            {axisMarkup}
            {timeAxisMarkup}
            <line x1="{PlotLeft}" y1="{PlotBottom}" x2="{PlotRight}" y2="{PlotBottom}" stroke="rgba(148, 163, 184, 0.44)" stroke-width="1.5" />
            <line x1="{PlotLeft}" y1="{PlotTop}" x2="{PlotLeft}" y2="{PlotBottom}" stroke="rgba(148, 163, 184, 0.44)" stroke-width="1.5" />
            <line x1="{PlotLeft}" y1="{lastY:0.0}" x2="{PlotRight}" y2="{lastY:0.0}" stroke="{details.ColorEnd}" stroke-opacity="0.16" stroke-width="1.1" stroke-dasharray="6 8" />

            <g clip-path="url(#plotClip-{chartId})">
            {seriesMarkup}
              <circle cx="{firstX:0.0}" cy="{firstY:0.0}" r="3.4" fill="#101218" stroke="{details.ColorStart}" stroke-opacity="0.72" stroke-width="2" />
            </g>
            <circle cx="{lastX:0.0}" cy="{lastY:0.0}" r="5.4" fill="#101218" stroke="{details.ColorEnd}" stroke-width="2.6" />
            <rect x="{latestLabelRectX:0.0}" y="{latestLabelRectY:0.0}" width="{latestLabelWidth:0.0}" height="{LatestValueRectHeight}" rx="{LatestValueRectRadius}" ry="{LatestValueRectRadius}" fill="#101218" fill-opacity="0.92" stroke="{details.ColorEnd}" stroke-opacity="0.42" stroke-width="1" />
            <text x="{latestLabelX:0.0}" y="{latestLabelY:0.0}" font-family="system-ui, sans-serif" font-size="13" font-weight="800" fill="#f8fafc" text-anchor="{latestLabelAnchor}">{safeCurrentText}</text>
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
            CalculateDynamicAxis(metricLower, min, max, out axisMin, out axisMax, out tickStep);
            return;
        }

        if (TryGetAxisSpec(metricLower, out var spec))
        {
            CalculateStableAxis(min, max, spec, out axisMin, out axisMax, out tickStep);
            return;
        }

        CalculateDynamicAxis(metricLower, min, max, out axisMin, out axisMax, out tickStep);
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
        string metricLower,
        double min,
        double max,
        out double axisMin,
        out double axisMax,
        out double tickStep
    )
    {
        if (TryGetAutoAxisSpec(metricLower, out var spec))
        {
            CalculateQuantizedAutoAxis(min, max, spec, out axisMin, out axisMax, out tickStep);
            return;
        }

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

    private static void CalculateQuantizedAutoAxis(
        double min,
        double max,
        AutoAxisSpec spec,
        out double axisMin,
        out double axisMax,
        out double tickStep
    )
    {
        tickStep = spec.TickStep;
        double range = Math.Abs(max - min);
        if (range < 0.0001)
        {
            range = spec.MinimumSpan;
        }

        double padding = Math.Max(range * spec.PaddingRatio, spec.BucketSize / 2.0);
        double requestedMin = min - padding;
        double requestedMax = max + padding;
        axisMin = Math.Floor(requestedMin / spec.BucketSize) * spec.BucketSize;
        double minimumAxisMax = axisMin + (Math.Ceiling(spec.MinimumSpan / spec.BucketSize) * spec.BucketSize);
        axisMax = Math.Max(minimumAxisMax, Math.Ceiling(requestedMax / spec.BucketSize) * spec.BucketSize);

        if (axisMin > min)
        {
            axisMin -= spec.BucketSize;
        }

        if (axisMax < max)
        {
            axisMax += spec.BucketSize;
        }
    }

    private static bool TryGetAxisSpec(string metricLower, out AxisSpec spec)
    {
        spec = metricLower switch
        {
            "temperature" or "temperature_c" => new AxisSpec(1.0, 0.5),
            "dew" or "dewpoint" or "dew_point" or "dew_point_c" => new AxisSpec(1.0, 0.5),
            "frost" or "frost_point" or "frost_point_c" => new AxisSpec(1.0, 0.5),
            "wet_bulb" or "wet_bulb_temperature" or "wet_bulb_temperature_c" => new AxisSpec(1.0, 0.5),
            "heat_index" or "heat_index_c" => new AxisSpec(1.0, 0.5),
            "humidex" or "humidex_c" => new AxisSpec(1.0, 0.5),
            "apparent_temperature" or "apparent_temperature_c" => new AxisSpec(1.0, 0.5),
            "pressure" or "pressure_hpa" or "sea_level_pressure" or "sea_level_pressure_hpa" => new AxisSpec(1.0, 0.2),
            "pressure_trend" or "pressuretrend" or "pressure_trend_hpa_1h" => new AxisSpec(2.0, 0.5),
            "humidity" or "humidity_percent" or "relative_humidity_ratio" => new AxisSpec(5.0, 1.0),
            "gas_score" or "gas_score_percent" => new AxisSpec(10.0, 2.0),
            "humidity_compensated_gas_score" or "humidity_compensated_gas_score_percent" => new AxisSpec(10.0, 2.0),
            "gas_load" or "gas_load_percent" => new AxisSpec(10.0, 2.0),
            "condensation_risk" or "condensation_risk_percent" => new AxisSpec(10.0, 2.0),
            "relative_air_density" or "relative_air_density_percent" => new AxisSpec(5.0, 1.0),
            "estimated_iaq" or "estimated_iaq_index" => new AxisSpec(100.0, 25.0),
            "estimated_eco2" or "estimated_eco2_ppm" => new AxisSpec(100.0, 25.0),
            "estimated_bvoc" or "estimated_bvoc_ppm" => new AxisSpec(0.2, 0.05),
            "vpd" or "vapor_pressure_deficit" or "vapor_pressure_deficit_hpa" => new AxisSpec(1.0, 0.2),
            "actual_vapor_pressure" or "actual_vapor_pressure_hpa" => new AxisSpec(1.0, 0.2),
            "saturation_vapor_pressure" or "saturation_vapor_pressure_hpa" => new AxisSpec(1.0, 0.2),
            "absolute_humidity" or "absolutehumidity" or "absolute_humidity_g_m3" => new AxisSpec(1.0, 0.2),
            _ => default,
        };

        return spec.BucketSize > 0.0 && spec.TickStep > 0.0;
    }

    private static bool TryGetAutoAxisSpec(string metricLower, out AutoAxisSpec spec)
    {
        spec = metricLower switch
        {
            "temperature" or "temperature_c" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.14),
            "dew" or "dewpoint" or "dew_point" or "dew_point_c" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.14),
            "frost" or "frost_point" or "frost_point_c" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.14),
            "wet_bulb" or "wet_bulb_temperature" or "wet_bulb_temperature_c" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.14),
            "heat_index" or "heat_index_c" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.14),
            "humidex" or "humidex_c" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.14),
            "apparent_temperature" or "apparent_temperature_c" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.14),
            "pressure" or "pressure_hpa" or "sea_level_pressure" or "sea_level_pressure_hpa" => new AutoAxisSpec(
                0.2,
                0.2,
                1.0,
                0.12
            ),
            "pressure_trend" or "pressuretrend" or "pressure_trend_hpa_1h" => new AutoAxisSpec(0.5, 0.5, 2.0, 0.12),
            "humidity" or "humidity_percent" or "relative_humidity_ratio" => new AutoAxisSpec(1.0, 1.0, 4.0, 0.12),
            "gas_score" or "gas_score_percent" => new AutoAxisSpec(2.0, 2.0, 10.0, 0.12),
            "humidity_compensated_gas_score" or "humidity_compensated_gas_score_percent" => new AutoAxisSpec(
                2.0,
                2.0,
                10.0,
                0.12
            ),
            "gas_load" or "gas_load_percent" => new AutoAxisSpec(2.0, 2.0, 10.0, 0.12),
            "condensation_risk" or "condensation_risk_percent" => new AutoAxisSpec(2.0, 2.0, 10.0, 0.12),
            "relative_air_density" or "relative_air_density_percent" => new AutoAxisSpec(1.0, 1.0, 4.0, 0.12),
            "estimated_iaq" or "estimated_iaq_index" => new AutoAxisSpec(25.0, 25.0, 100.0, 0.12),
            "estimated_eco2" or "estimated_eco2_ppm" => new AutoAxisSpec(25.0, 25.0, 100.0, 0.12),
            "estimated_bvoc" or "estimated_bvoc_ppm" => new AutoAxisSpec(0.05, 0.05, 0.2, 0.12),
            "vpd" or "vapor_pressure_deficit" or "vapor_pressure_deficit_hpa" => new AutoAxisSpec(0.2, 0.2, 1.0, 0.12),
            "actual_vapor_pressure" or "actual_vapor_pressure_hpa" => new AutoAxisSpec(0.2, 0.2, 1.0, 0.12),
            "saturation_vapor_pressure" or "saturation_vapor_pressure_hpa" => new AutoAxisSpec(0.2, 0.2, 1.0, 0.12),
            "absolute_humidity" or "absolutehumidity" or "absolute_humidity_g_m3" => new AutoAxisSpec(
                0.2,
                0.2,
                1.0,
                0.12
            ),
            _ => default,
        };

        return spec.BucketSize > 0.0 && spec.TickStep > 0.0 && spec.MinimumSpan > 0.0;
    }

    private static bool TryGetSpikeFilterSpec(string metricLower, out SpikeFilterSpec spec)
    {
        spec = metricLower switch
        {
            "temperature" or "temperature_c" => new SpikeFilterSpec(0.35, 0.25),
            "dew" or "dewpoint" or "dew_point" or "dew_point_c" => new SpikeFilterSpec(0.35, 0.25),
            "frost" or "frost_point" or "frost_point_c" => new SpikeFilterSpec(0.35, 0.25),
            "wet_bulb" or "wet_bulb_temperature" or "wet_bulb_temperature_c" => new SpikeFilterSpec(0.35, 0.25),
            "heat_index" or "heat_index_c" => new SpikeFilterSpec(0.35, 0.25),
            "humidex" or "humidex_c" => new SpikeFilterSpec(0.35, 0.25),
            "apparent_temperature" or "apparent_temperature_c" => new SpikeFilterSpec(0.35, 0.25),
            "humidity" or "humidity_percent" or "relative_humidity_ratio" => new SpikeFilterSpec(1.5, 0.75),
            "pressure" or "pressure_hpa" or "sea_level_pressure" or "sea_level_pressure_hpa" => new SpikeFilterSpec(
                0.35,
                0.2
            ),
            "vpd" or "vapor_pressure_deficit" or "vapor_pressure_deficit_hpa" => new SpikeFilterSpec(0.35, 0.2),
            "actual_vapor_pressure" or "actual_vapor_pressure_hpa" => new SpikeFilterSpec(0.35, 0.2),
            "saturation_vapor_pressure" or "saturation_vapor_pressure_hpa" => new SpikeFilterSpec(0.35, 0.2),
            "absolute_humidity" or "absolutehumidity" or "absolute_humidity_g_m3" => new SpikeFilterSpec(0.35, 0.2),
            _ => default,
        };

        return spec.TriggerDelta > 0.0 && spec.NeighborDelta >= 0.0;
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
        finally
        {
            axisMarkup.Dispose();
        }
    }

    private static string RenderTimeAxisMarkup(
        int plotLeft,
        int plotTop,
        int plotRight,
        int plotBottom,
        long firstTimestamp,
        long lastTimestamp,
        TimeZoneInfo displayTimeZone
    )
    {
        long axisSpanTicks = lastTimestamp - firstTimestamp;
        if (axisSpanTicks <= 0)
        {
            return string.Empty;
        }

        long stepTicks = ChooseTimeTickStep(axisSpanTicks);
        DateTimeOffset startLocal = ConvertUtcTicks(firstTimestamp, displayTimeZone);
        DateTimeOffset endLocal = ConvertUtcTicks(lastTimestamp, displayTimeZone);
        DateTimeOffset firstTickLocal = AlignFirstTimeTick(startLocal, stepTicks, displayTimeZone);
        int tickCount = CountTimeTicks(firstTickLocal, endLocal, stepTicks, displayTimeZone);

        while (tickCount > MaxTimeTickCount && TryGetNextTimeTickStep(stepTicks, out long nextStepTicks))
        {
            stepTicks = nextStepTicks;
            firstTickLocal = AlignFirstTimeTick(startLocal, stepTicks, displayTimeZone);
            tickCount = CountTimeTicks(firstTickLocal, endLocal, stepTicks, displayTimeZone);
        }

        if (tickCount == 0)
        {
            firstTickLocal = ConvertUtcTicks(firstTimestamp + (axisSpanTicks / 2), displayTimeZone);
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
                DateTimeOffset tickLocal = firstTickLocal;
                tickLocal <= endLocal && tickGuard < tickCount && tickGuard < MaxTimeTickCount;
                tickLocal = AddLocalTicks(tickLocal, stepTicks, displayTimeZone)
            )
            {
                long tickTicks = tickLocal.UtcTicks;
                double x = CalculateX(0, 2, tickTicks, firstTimestamp, lastTimestamp, plotLeft, plotRight);
                string label = FormatTimeTickLabel(tickLocal, axisSpanTicks, stepTicks);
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
        finally
        {
            axisMarkup.Dispose();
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

    private static DateTimeOffset AlignFirstTimeTick(
        DateTimeOffset startLocal,
        long stepTicks,
        TimeZoneInfo displayTimeZone
    )
    {
        DateTime localTime = startLocal.DateTime;
        if (stepTicks >= TimeSpan.TicksPerDay)
        {
            DateTime nextDate = localTime.TimeOfDay == TimeSpan.Zero ? localTime.Date : localTime.Date.AddDays(1);
            return CreateLocalTime(nextDate, displayTimeZone);
        }

        DateTime dayStart = localTime.Date;
        long ticksSinceDayStart = localTime.Ticks - dayStart.Ticks;
        long tickIndex = (ticksSinceDayStart + stepTicks - 1) / stepTicks;
        return CreateLocalTime(dayStart.AddTicks(tickIndex * stepTicks), displayTimeZone);
    }

    private static int CountTimeTicks(
        DateTimeOffset firstTickLocal,
        DateTimeOffset endLocal,
        long stepTicks,
        TimeZoneInfo displayTimeZone
    )
    {
        int count = 0;
        for (
            DateTimeOffset tickLocal = firstTickLocal;
            tickLocal <= endLocal && count <= MaxTimeTickCount + 1;
            tickLocal = AddLocalTicks(tickLocal, stepTicks, displayTimeZone)
        )
        {
            count++;
        }

        return count;
    }

    private static DateTimeOffset AddLocalTicks(DateTimeOffset local, long stepTicks, TimeZoneInfo displayTimeZone) =>
        CreateLocalTime(local.DateTime.AddTicks(stepTicks), displayTimeZone);

    private static DateTimeOffset ConvertUtcTicks(long utcTicks, TimeZoneInfo displayTimeZone) =>
        TimeZoneInfo.ConvertTime(new DateTimeOffset(utcTicks, TimeSpan.Zero), displayTimeZone);

    private static DateTimeOffset CreateLocalTime(DateTime localTime, TimeZoneInfo displayTimeZone)
    {
        localTime = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);
        for (int skippedMinutes = 0; displayTimeZone.IsInvalidTime(localTime) && skippedMinutes < 180; skippedMinutes++)
        {
            localTime = localTime.AddMinutes(1);
        }

        return new DateTimeOffset(localTime, displayTimeZone.GetUtcOffset(localTime));
    }

    private static string FormatTimeAxisLabel(TimeZoneInfo displayTimeZone, long referenceUtcTicks)
    {
        TimeSpan offset = ConvertUtcTicks(referenceUtcTicks, displayTimeZone).Offset;
        return offset == TimeSpan.Zero ? "Time (UTC)" : $"Host time ({MeteoFormatter.FormatUtcOffset(offset)})";
    }

    private static string FormatTimeTickLabel(DateTimeOffset localTime, long axisSpanTicks, long stepTicks)
    {
        string format = (axisSpanTicks, stepTicks) switch
        {
            (< TimeSpan.TicksPerMinute * 10, _) => "HH:mm:ss",
            (< TimeSpan.TicksPerHour * 12, < TimeSpan.TicksPerMinute) => "HH:mm:ss",
            (>= TimeSpan.TicksPerDay * 2, _) => "MMM d",
            (>= TimeSpan.TicksPerHour * 12, _) => "MMM d HH:mm",
            _ => "HH:mm",
        };

        return localTime.ToString(format, CultureInfo.InvariantCulture);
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

        var meteorology = row.CalculateMeteorology();

        double? derivedValue = metric switch
        {
            "relative_humidity_ratio" => meteorology.RelativeHumidityRatio,
            "dew" or "dewpoint" or "dew_point" or "dew_point_c" => meteorology.DewPointC,
            "frost" or "frost_point" or "frost_point_c" => meteorology.FrostPointC,
            "wet_bulb" or "wet_bulb_temperature" or "wet_bulb_temperature_c" => meteorology.WetBulbTemperatureC,
            "dew_point_depression" or "dew_point_depression_c" => meteorology.DewPointDepressionC,
            "saturation_vapor_pressure" or "saturation_vapor_pressure_hpa" => meteorology.SaturationVaporPressureHPa,
            "saturation_vapor_pressure_over_ice" or "saturation_vapor_pressure_over_ice_hpa" =>
                meteorology.SaturationVaporPressureOverIceHPa,
            "vapor_pressure" or "actual_vapor_pressure" or "actual_vapor_pressure_hpa" =>
                meteorology.ActualVaporPressureHPa,
            "vpd" or "vapor_pressure_deficit" or "vapor_pressure_deficit_hpa" => meteorology.VaporPressureDeficitHPa,
            "absolute_humidity" or "absolutehumidity" or "absolute_humidity_g_m3" => meteorology.AbsoluteHumidityGM3,
            "mixing_ratio" or "mixing_ratio_g_kg" => meteorology.MixingRatioGKg,
            "saturation_mixing_ratio" or "saturation_mixing_ratio_g_kg" => meteorology.SaturationMixingRatioGKg,
            "specific_humidity" or "specific_humidity_g_kg" => meteorology.SpecificHumidityGKg,
            "dry_air_partial_pressure" or "dry_air_partial_pressure_hpa" => meteorology.DryAirPartialPressureHPa,
            "dry_air_density" or "dry_air_density_kg_m3" => meteorology.DryAirDensityKgM3,
            "moist_air_density" or "moist_air_density_kg_m3" => meteorology.MoistAirDensityKgM3,
            "virtual_temperature" or "virtual_temperature_c" => meteorology.VirtualTemperatureC,
            "potential_temperature" or "potential_temperature_k" => meteorology.PotentialTemperatureK,
            "virtual_potential_temperature" or "virtual_potential_temperature_k" =>
                meteorology.VirtualPotentialTemperatureK,
            "equivalent_potential_temperature" or "equivalent_potential_temperature_k" =>
                meteorology.EquivalentPotentialTemperatureK,
            "wet_bulb_potential_temperature" or "wet_bulb_potential_temperature_k" =>
                meteorology.WetBulbPotentialTemperatureK,
            "specific_enthalpy" or "specific_enthalpy_kj_kg" => meteorology.SpecificEnthalpyKJKg,
            "sensible_enthalpy" or "sensible_enthalpy_kj_kg" => meteorology.SensibleEnthalpyKJKg,
            "latent_enthalpy" or "latent_enthalpy_kj_kg" => meteorology.LatentEnthalpyKJKg,
            "sensible_heat_fraction" => meteorology.SensibleHeatFraction,
            "latent_heat_fraction" => meteorology.LatentHeatFraction,
            "moist_air_heat_capacity" or "moist_air_specific_heat_j_kg_k" => meteorology.MoistAirSpecificHeatJPerKgK,
            "moist_air_gas_constant" or "moist_air_specific_gas_constant_j_kg_k" =>
                meteorology.MoistAirSpecificGasConstantJPerKgK,
            "heat_capacity_ratio" => meteorology.HeatCapacityRatio,
            "speed_of_sound" or "speed_of_sound_mps" => meteorology.SpeedOfSoundMps,
            "dynamic_viscosity" or "dynamic_viscosity_pa_s" => meteorology.DynamicViscosityPaS,
            "kinematic_viscosity" or "kinematic_viscosity_m2_s" => meteorology.KinematicViscosityM2S,
            "thermal_conductivity" or "thermal_conductivity_w_m_k" => meteorology.ThermalConductivityWPerMK,
            "thermal_diffusivity" or "thermal_diffusivity_m2_s" => meteorology.ThermalDiffusivityM2S,
            "prandtl_number" => meteorology.PrandtlNumber,
            "total_molar_density" or "total_molar_density_mol_m3" => meteorology.TotalMolarDensityMolM3,
            "water_vapor_molar_density" or "water_vapor_molar_density_mol_m3" =>
                meteorology.WaterVaporMolarDensityMolM3,
            "water_vapor_molecules" or "water_vapor_molecules_m3" => meteorology.WaterVaporMoleculesPerM3,
            "dry_air_mole_fraction" => meteorology.DryAirMoleFraction,
            "water_vapor_mole_fraction" => meteorology.WaterVaporMoleFraction,
            "mean_molar_mass" or "mean_molar_mass_g_mol" => meteorology.MeanMolarMassGPerMol,
            "oxygen_partial_pressure" or "oxygen_partial_pressure_hpa" => meteorology.OxygenPartialPressureHPa,
            "lcl" or "lifted_condensation_level" or "lifted_condensation_level_m" =>
                meteorology.LiftedCondensationLevelM,
            "pressure_altitude" or "pressure_altitude_m" => meteorology.PressureAltitudeM,
            "density_altitude" or "density_altitude_m" => meteorology.DensityAltitudeM,
            "relative_air_density" or "relative_air_density_percent" => meteorology.RelativeAirDensityPercent,
            "sea_level_pressure" or "sea_level_pressure_hpa" => !row.HasPressure
            || row.Endpoint.ElevationM is not double elevationM
            || meteorology.VirtualTemperatureC is not double virtualTemperatureC
                ? null
                : MeteorologyCalculator.CalculateSeaLevelPressureHPa(row.PressureHPa, elevationM, virtualTemperatureC),
            "vertical_speed" or "vertical_speed_mps" => !row.HasPressure
            || row.PressureTrendHPa1h is not double pressureTrendHPa1h
            || meteorology.VirtualTemperatureC is not double verticalTemperatureC
                ? null
                : MeteorologyCalculator.CalculateVerticalSpeedMps(
                    pressureTrendHPa1h,
                    row.PressureHPa,
                    verticalTemperatureC
                ),
            "moist_static_energy" or "moist_static_energy_kj_kg" => !row.HasTemperature
            || row.Endpoint.ElevationM is not double moistStaticEnergyElevationM
            || meteorology.SpecificHumidityGKg is not double specificHumidityGKg
                ? null
                : MeteorologyCalculator.CalculateMoistStaticEnergyKJKg(
                    row.TemperatureC,
                    specificHumidityGKg,
                    moistStaticEnergyElevationM
                ),
            "radio_refractivity" or "radio_refractivity_n" => meteorology.RadioRefractivityN,
            "refractive_index" => meteorology.RefractiveIndex,
            "heat_index" or "heat_index_c" => meteorology.HeatIndexC,
            "humidex" or "humidex_c" => meteorology.HumidexC,
            "apparent_temperature" or "apparent_temperature_c" => meteorology.ApparentTemperatureC,
            "cloud_base" or "cloud_base_estimate" or "cloud_base_estimate_m" => meteorology.CloudBaseEstimateM,
            "humidifier_control_error" or "humidifier_control_error_percent" =>
                meteorology.HumidifierControlErrorPercent,
            "dehumidifier_control_error" or "dehumidifier_control_error_percent" =>
                meteorology.DehumidifierControlErrorPercent,
            "condensation_risk" or "condensation_risk_percent" => meteorology.CondensationRiskPercent,
            "gas_score" or "iaq" or "gas_score_percent" => meteorology.GasScorePercent,
            "estimated_iaq" or "estimated_iaq_index" => meteorology.EstimatedIaqIndex,
            "humidity_compensated_gas_score" or "humidity_compensated_gas_score_percent" =>
                meteorology.HumidityCompensatedGasScorePercent,
            "gas_load" or "gas_load_percent" => meteorology.GasLoadPercent,
            "estimated_eco2" or "estimated_eco2_ppm" => meteorology.EstimatedEco2Ppm,
            "estimated_bvoc" or "estimated_bvoc_ppm" => meteorology.EstimatedBvocPpm,
            "gas_conductance" or "gas_conductance_micro_siemens" => meteorology.GasConductanceMicroSiemens,
            "gas_baseline_ratio" => meteorology.GasBaselineRatio,
            "log_gas_resistance" or "log10_gas_resistance" => meteorology.Log10GasResistance,
            "gas_baseline_log_delta" or "gas_baseline_log10_delta" => meteorology.GasBaselineLog10Delta,
            "boiling_point" or "boiling_point_c" => meteorology.BoilingPointC,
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
