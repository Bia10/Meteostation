using System.Globalization;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Host;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class FailureEndpoints
{
    private const int DefaultCount = 100;

    public static IEndpointRouteBuilder MapFailureEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/failures",
            async (
                string? stationId,
                string? range,
                string? state,
                string? category,
                string? message,
                string? adapterSerial,
                int? count,
                int? page,
                IMeteoStationSettings settings,
                IFailureStore failureStore,
                IReadingStore readings,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                await settings.InitializeAsync(ct);
                bool textGlowEnabled = settings.Current.Ui.TextGlowEnabled;
                string? normalizedStationId = string.IsNullOrWhiteSpace(stationId) ? null : stationId.Trim();
                (TimeSpan span, string normalizedRange) = ReadingRange.Normalize(range);
                SensorState? normalizedState = NormalizeState(state, out string normalizedStateLabel);
                string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
                string? normalizedMessage = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
                string? normalizedAdapterSerial = string.IsNullOrWhiteSpace(adapterSerial)
                    ? null
                    : adapterSerial.Trim();
                int normalizedCount = NormalizeCount(count);

                DateTimeOffset to = DateTimeOffset.UtcNow;
                DateTimeOffset from = to - span;
                var failures = await failureStore.QueryAsync(
                    normalizedStationId,
                    from,
                    to,
                    ReadingRange.GetChartQueryLimit(normalizedRange),
                    ct
                );
                IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames = StationDisplayLookup.Create(
                    await readings.GetLatestForAllStationsAsync(ct)
                );
                int totalCount = CountMatchingRows(
                    failures,
                    normalizedState,
                    normalizedCategory,
                    normalizedMessage,
                    normalizedAdapterSerial,
                    ct
                );
                int totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / normalizedCount);
                int normalizedPage = Math.Clamp(page ?? 1, 1, totalPages);
                int skip = (normalizedPage - 1) * normalizedCount;
                FailureEventView[] views = BuildPageViews(
                    failures,
                    stationDisplayNames,
                    normalizedState,
                    normalizedCategory,
                    normalizedMessage,
                    normalizedAdapterSerial,
                    skip,
                    normalizedCount,
                    ct
                );
                int firstItemNumber = totalCount == 0 ? 0 : skip + 1;
                int lastItemNumber = totalCount == 0 ? 0 : skip + views.Length;

                context.Response.ContentType = "text/html; charset=utf-8";
                await Failures
                    .Create(
                        new FailureListView(
                            DateTimeOffset.UtcNow,
                            textGlowEnabled,
                            normalizedStationId,
                            normalizedRange,
                            normalizedStateLabel,
                            normalizedCategory,
                            normalizedMessage,
                            normalizedAdapterSerial,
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

    private static int NormalizeCount(int? count) =>
        count switch
        {
            25 or 50 or 100 or 250 or 500 => count.Value,
            _ => DefaultCount,
        };

    private static SensorState? NormalizeState(string? state, out string label)
    {
        if (
            !string.IsNullOrWhiteSpace(state)
            && !state.Equals("all", StringComparison.OrdinalIgnoreCase)
            && Enum.TryParse(state, ignoreCase: true, out SensorState parsedState)
        )
        {
            label = MeteoFormatter.LabelForSensorState(parsedState);
            return parsedState;
        }

        label = "all";
        return null;
    }

    private static int CountMatchingRows(
        FailureEvent[] failures,
        SensorState? state,
        string? category,
        string? message,
        string? adapterSerial,
        CancellationToken cancellationToken
    )
    {
        int total = 0;
        for (int failureIndex = 0; failureIndex < failures.Length; failureIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (MatchesFilters(in failures[failureIndex], state, category, message, adapterSerial))
            {
                total++;
            }
        }

        return total;
    }

    private static FailureEventView[] BuildPageViews(
        FailureEvent[] failures,
        IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames,
        SensorState? state,
        string? category,
        string? message,
        string? adapterSerial,
        int skip,
        int count,
        CancellationToken cancellationToken
    )
    {
        var views = new List<FailureEventView>(count);
        int matchIndex = 0;
        for (int failureIndex = 0; failureIndex < failures.Length && views.Count < count; failureIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!MatchesFilters(in failures[failureIndex], state, category, message, adapterSerial))
            {
                continue;
            }

            if (matchIndex >= skip)
            {
                views.Add(
                    ToView(
                        in failures[failureIndex],
                        StationDisplayLookup.Resolve(
                            stationDisplayNames,
                            failures[failureIndex].StationId,
                            failures[failureIndex].AdapterSerial
                        )
                    )
                );
            }

            matchIndex++;
        }

        return [.. views];
    }

    private static bool MatchesFilters(
        in FailureEvent failure,
        SensorState? state,
        string? category,
        string? message,
        string? adapterSerial
    ) =>
        (state is null || failure.State == state)
        && MatchesText(failure.Category, category)
        && MatchesText(failure.Message, message)
        && MatchesText(failure.AdapterSerial, adapterSerial);

    private static bool MatchesText(string value, string? filter) =>
        filter is null || value.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private static FailureEventView ToView(in FailureEvent failure, StationDisplayNames displayNames)
    {
        string state = MeteoFormatter.LabelForSensorState(failure.State);
        return new FailureEventView(
            failure.Id,
            failure.ObservedAtUtc,
            failure.StationId,
            displayNames.StationName,
            failure.AdapterSerial,
            string.IsNullOrWhiteSpace(displayNames.AdapterName) ? failure.AdapterSerial : displayNames.AdapterName,
            MeteoFormatter.FormatI2cAddress(failure.I2cAddress),
            state,
            MeteoFormatter.CssForSensorState(failure.State),
            failure.Category,
            failure.Message,
            failure.ConsecutiveFailures,
            failure.LastSuccessUtc
        );
    }
}
