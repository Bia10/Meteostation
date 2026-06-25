using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class AlertEndpoints
{
    public static IEndpointRouteBuilder MapAlertEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/alerts",
            async (
                string? stationId,
                string? range,
                string? severity,
                string? rule,
                string? message,
                int? count,
                int? page,
                IMeteoStationSettings settings,
                IAlertStore alertStore,
                IReadingStore readings,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                await settings.InitializeAsync(ct);
                bool textGlowEnabled = settings.Current.Ui.TextGlowEnabled;
                string? normalizedStationId = string.IsNullOrWhiteSpace(stationId) ? null : stationId.Trim();
                (TimeSpan span, string normalizedRange) = ReadingRange.Normalize(range);
                AlertSeverity? normalizedSeverity = NormalizeSeverity(severity, out string normalizedSeverityLabel);
                string? normalizedRule = string.IsNullOrWhiteSpace(rule) ? null : rule.Trim();
                string? normalizedMessage = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
                int normalizedCount = HostListOptions.NormalizePageSize(count, HostListOptions.Alerts);

                DateTimeOffset to = DateTimeOffset.UtcNow;
                DateTimeOffset from = to - span;
                int requestedPage = HostListOptions.NormalizePage(page);
                int skip = HostListOptions.CalculateSkip(requestedPage, normalizedCount);

                var queryResult = await alertStore.QueryAsync(
                    new AlertEventQuery(
                        normalizedStationId,
                        from,
                        to,
                        skip,
                        normalizedCount,
                        normalizedSeverity,
                        normalizedRule,
                        normalizedMessage
                    ),
                    ct
                );
                IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames = StationDisplayLookup.Create(
                    await readings.GetLatestForAllStationsAsync(ct)
                );
                int totalCount = queryResult.TotalCount;
                int totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / normalizedCount);
                int normalizedPage = Math.Clamp(requestedPage, 1, totalPages);
                if (normalizedPage != requestedPage && totalCount > 0)
                {
                    skip = HostListOptions.CalculateSkip(normalizedPage, normalizedCount);
                    queryResult = await alertStore.QueryAsync(
                        new AlertEventQuery(
                            normalizedStationId,
                            from,
                            to,
                            skip,
                            normalizedCount,
                            normalizedSeverity,
                            normalizedRule,
                            normalizedMessage
                        ),
                        ct
                    );
                }

                AlertView[] views = BuildPageViews(queryResult.Rows, stationDisplayNames, ct);
                int firstItemNumber = totalCount == 0 ? 0 : skip + 1;
                int lastItemNumber = totalCount == 0 ? 0 : skip + views.Length;

                context.Response.ContentType = "text/html; charset=utf-8";
                await Alerts
                    .Create(
                        new AlertListView(
                            DateTimeOffset.UtcNow,
                            textGlowEnabled,
                            normalizedStationId,
                            normalizedRange,
                            normalizedSeverityLabel,
                            normalizedRule,
                            normalizedMessage,
                            normalizedCount,
                            normalizedPage,
                            totalCount,
                            totalPages,
                            firstItemNumber,
                            lastItemNumber,
                            views
                        )
                    )
                    .RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }

    private static AlertSeverity? NormalizeSeverity(string? severity, out string label)
    {
        if (
            !string.IsNullOrWhiteSpace(severity)
            && !severity.Equals("all", StringComparison.OrdinalIgnoreCase)
            && Enum.TryParse(severity, ignoreCase: true, out AlertSeverity parsedSeverity)
        )
        {
            label = MeteoFormatter.LabelForAlertSeverity(parsedSeverity);
            return parsedSeverity;
        }

        label = "all";
        return null;
    }

    private static AlertView[] BuildPageViews(
        AlertEvent[] rows,
        IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames,
        CancellationToken cancellationToken
    )
    {
        var views = new AlertView[rows.Length];
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            views[rowIndex] = ViewMapping.ToView(
                in rows[rowIndex],
                StationDisplayLookup.Resolve(stationDisplayNames, rows[rowIndex].StationId).StationName
            );
        }

        return views;
    }
}
