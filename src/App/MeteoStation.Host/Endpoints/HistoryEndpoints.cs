using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class HistoryEndpoints
{
    private const int DefaultCount = 50;

    private readonly record struct HistoryFilterRange(double? Min, double? Max);

    private readonly record struct HistoryFilters(
        ReadingQuality? Quality,
        HistoryFilterRange Temperature,
        HistoryFilterRange Humidity,
        HistoryFilterRange Pressure,
        HistoryFilterRange Gas
    );

    public static IEndpointRouteBuilder MapHistoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/history",
            async (
                string? stationId,
                string? range,
                string? quality,
                int? count,
                int? page,
                double? minTemp,
                double? maxTemp,
                double? minRh,
                double? maxRh,
                double? minPressure,
                double? maxPressure,
                double? minGas,
                double? maxGas,
                IMeteoStationSettings settings,
                IReadingStore readings,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                await settings.InitializeAsync(ct);
                bool textGlowEnabled = settings.Current.Ui.TextGlowEnabled;
                string? normalizedStationId = string.IsNullOrWhiteSpace(stationId) ? null : stationId.Trim();
                (TimeSpan span, string normalizedRange) = ReadingRange.Normalize(range);
                ReadingQuality? normalizedQuality = NormalizeQuality(quality, out string normalizedQualityLabel);
                int normalizedCount = NormalizeCount(count);
                var filters = new HistoryFilters(
                    normalizedQuality,
                    NormalizeBounds(minTemp, maxTemp),
                    NormalizeBounds(minRh, maxRh),
                    NormalizeBounds(minPressure, maxPressure),
                    NormalizeBounds(minGas, maxGas)
                );

                DateTimeOffset to = DateTimeOffset.UtcNow;
                DateTimeOffset from = to - span;

                var rows = await readings.QueryAsync(
                    normalizedStationId,
                    from,
                    to,
                    ReadingRange.GetChartQueryLimit(normalizedRange),
                    ct
                );
                int totalCount = CountMatchingRows(rows, filters, ct);
                int totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / normalizedCount);
                int normalizedPage = Math.Clamp(page ?? 1, 1, totalPages);
                int skip = (normalizedPage - 1) * normalizedCount;
                StationLatestView[] views = BuildPageViews(rows, filters, skip, normalizedCount, ct);
                int firstItemNumber = totalCount == 0 ? 0 : skip + 1;
                int lastItemNumber = totalCount == 0 ? 0 : skip + views.Length;

                context.Response.ContentType = "text/html; charset=utf-8";
                await History
                    .Create(
                        new HistoryView(
                            DateTimeOffset.UtcNow,
                            textGlowEnabled,
                            normalizedStationId,
                            normalizedRange,
                            normalizedQualityLabel,
                            normalizedCount,
                            normalizedPage,
                            totalCount,
                            totalPages,
                            firstItemNumber,
                            lastItemNumber,
                            filters.Temperature.Min,
                            filters.Temperature.Max,
                            filters.Humidity.Min,
                            filters.Humidity.Max,
                            filters.Pressure.Min,
                            filters.Pressure.Max,
                            filters.Gas.Min,
                            filters.Gas.Max,
                            views
                        )
                    )
                    .RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }

    private static ReadingQuality? NormalizeQuality(string? quality, out string label)
    {
        if (
            !string.IsNullOrWhiteSpace(quality)
            && !quality.Equals("all", StringComparison.OrdinalIgnoreCase)
            && Enum.TryParse(quality, ignoreCase: true, out ReadingQuality parsedQuality)
        )
        {
            label = MeteoFormatter.LabelForQuality(parsedQuality);
            return parsedQuality;
        }

        label = "all";
        return null;
    }

    private static int NormalizeCount(int? count) =>
        count switch
        {
            10 or 25 or 50 or 100 or 250 or 500 => count.Value,
            _ => DefaultCount,
        };

    private static HistoryFilterRange NormalizeBounds(double? min, double? max)
    {
        min = NormalizeNumber(min);
        max = NormalizeNumber(max);

        return min is double minValue && max is double maxValue && minValue > maxValue
            ? new HistoryFilterRange(maxValue, minValue)
            : new HistoryFilterRange(min, max);
    }

    private static double? NormalizeNumber(double? value) =>
        value is double number && double.IsFinite(number) ? number : null;

    private static int CountMatchingRows(
        ProcessedWeatherReading[] rows,
        HistoryFilters filters,
        CancellationToken cancellationToken
    )
    {
        int total = 0;
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (MatchesFilters(in rows[rowIndex], filters))
            {
                total++;
            }
        }

        return total;
    }

    private static StationLatestView[] BuildPageViews(
        ProcessedWeatherReading[] rows,
        HistoryFilters filters,
        int skip,
        int count,
        CancellationToken cancellationToken
    )
    {
        var views = new StationLatestView[count];
        int viewCount = 0;
        int matchIndex = 0;
        for (int rowIndex = 0; rowIndex < rows.Length && viewCount < count; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!MatchesFilters(in rows[rowIndex], filters))
            {
                continue;
            }

            if (matchIndex >= skip)
            {
                views[viewCount] = ViewMapping.ToView(in rows[rowIndex]);
                viewCount++;
            }

            matchIndex++;
        }

        if (viewCount == views.Length)
        {
            return views;
        }

        Array.Resize(ref views, viewCount);
        return views;
    }

    private static bool MatchesFilters(in ProcessedWeatherReading row, HistoryFilters filters) =>
        (filters.Quality is null || row.Quality == filters.Quality)
        && MatchesValue(row.HasTemperature, row.TemperatureC, filters.Temperature)
        && MatchesValue(row.HasHumidity, row.HumidityPercent, filters.Humidity)
        && MatchesValue(row.HasPressure, row.PressureHPa, filters.Pressure)
        && MatchesValue(row.HasGasResistance, row.GasResistanceOhms, filters.Gas);

    private static bool MatchesValue(bool hasValue, double value, HistoryFilterRange filter)
    {
        if (filter.Min is null && filter.Max is null)
            return true;

        if (!hasValue)
            return false;

        return (filter.Min is null || value >= filter.Min.Value) && (filter.Max is null || value <= filter.Max.Value);
    }
}
