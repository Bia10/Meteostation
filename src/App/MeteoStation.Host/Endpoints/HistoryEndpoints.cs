using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class HistoryEndpoints
{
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
                int normalizedCount = HostListOptions.NormalizePageSize(count, HostListOptions.History);
                var filters = new HistoryFilters(
                    normalizedQuality,
                    NormalizeBounds(minTemp, maxTemp),
                    NormalizeBounds(minRh, maxRh),
                    NormalizeBounds(minPressure, maxPressure),
                    NormalizeBounds(minGas, maxGas)
                );

                DateTimeOffset to = DateTimeOffset.UtcNow;
                DateTimeOffset from = to - span;
                int requestedPage = HostListOptions.NormalizePage(page);
                int skip = HostListOptions.CalculateSkip(requestedPage, normalizedCount);

                var queryResult = await readings.QueryAsync(
                    new ReadingQuery(
                        normalizedStationId,
                        from,
                        to,
                        skip,
                        normalizedCount,
                        normalizedQuality,
                        filters.Temperature.Min,
                        filters.Temperature.Max,
                        filters.Humidity.Min,
                        filters.Humidity.Max,
                        filters.Pressure.Min,
                        filters.Pressure.Max,
                        filters.Gas.Min,
                        filters.Gas.Max
                    ),
                    ct
                );
                int totalCount = queryResult.TotalCount;
                int totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / normalizedCount);
                int normalizedPage = Math.Clamp(requestedPage, 1, totalPages);
                if (normalizedPage != requestedPage && totalCount > 0)
                {
                    skip = HostListOptions.CalculateSkip(normalizedPage, normalizedCount);
                    queryResult = await readings.QueryAsync(
                        new ReadingQuery(
                            normalizedStationId,
                            from,
                            to,
                            skip,
                            normalizedCount,
                            normalizedQuality,
                            filters.Temperature.Min,
                            filters.Temperature.Max,
                            filters.Humidity.Min,
                            filters.Humidity.Max,
                            filters.Pressure.Min,
                            filters.Pressure.Max,
                            filters.Gas.Min,
                            filters.Gas.Max
                        ),
                        ct
                    );
                }

                StationLatestView[] views = BuildPageViews(queryResult.Rows, ct);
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

    private static StationLatestView[] BuildPageViews(
        ProcessedWeatherReading[] rows,
        CancellationToken cancellationToken
    )
    {
        var views = new StationLatestView[rows.Length];
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            views[rowIndex] = ViewMapping.ToView(in rows[rowIndex]);
        }

        return views;
    }
}
