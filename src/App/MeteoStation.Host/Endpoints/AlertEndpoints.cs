using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class AlertEndpoints
{
    private const int DefaultCount = 50;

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
                int normalizedCount = NormalizeCount(count);

                DateTimeOffset to = DateTimeOffset.UtcNow;
                DateTimeOffset from = to - span;

                var rows = await alertStore.QueryAsync(
                    normalizedStationId,
                    from,
                    to,
                    ReadingRange.GetChartQueryLimit(normalizedRange),
                    ct
                );
                IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames = StationDisplayLookup.Create(
                    await readings.GetLatestForAllStationsAsync(ct)
                );
                int totalCount = CountMatchingRows(rows, normalizedSeverity, normalizedRule, normalizedMessage, ct);
                int totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / normalizedCount);
                int normalizedPage = Math.Clamp(page ?? 1, 1, totalPages);
                int skip = (normalizedPage - 1) * normalizedCount;
                AlertView[] views = BuildPageViews(
                    rows,
                    stationDisplayNames,
                    normalizedSeverity,
                    normalizedRule,
                    normalizedMessage,
                    skip,
                    normalizedCount,
                    ct
                );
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

    private static int NormalizeCount(int? count) =>
        count switch
        {
            10 or 25 or 50 or 100 or 250 or 500 => count.Value,
            _ => DefaultCount,
        };

    private static int CountMatchingRows(
        AlertEvent[] rows,
        AlertSeverity? severity,
        string? rule,
        string? message,
        CancellationToken cancellationToken
    )
    {
        int total = 0;
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (MatchesFilters(in rows[rowIndex], severity, rule, message))
            {
                total++;
            }
        }

        return total;
    }

    private static AlertView[] BuildPageViews(
        AlertEvent[] rows,
        IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames,
        AlertSeverity? severity,
        string? rule,
        string? message,
        int skip,
        int count,
        CancellationToken cancellationToken
    )
    {
        var views = new List<AlertView>(count);
        int matchIndex = 0;
        for (int rowIndex = 0; rowIndex < rows.Length && views.Count < count; rowIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!MatchesFilters(in rows[rowIndex], severity, rule, message))
            {
                continue;
            }

            if (matchIndex >= skip)
            {
                views.Add(
                    ViewMapping.ToView(
                        in rows[rowIndex],
                        StationDisplayLookup.Resolve(stationDisplayNames, rows[rowIndex].StationId).StationName
                    )
                );
            }

            matchIndex++;
        }

        return [.. views];
    }

    private static bool MatchesFilters(in AlertEvent row, AlertSeverity? severity, string? rule, string? message) =>
        (severity is null || row.Severity == severity)
        && MatchesText(row.RuleName, rule)
        && MatchesText(row.Message, message);

    private static bool MatchesText(string value, string? filter) =>
        filter is null || value.Contains(filter, StringComparison.OrdinalIgnoreCase);
}
