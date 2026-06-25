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
                int normalizedCount = HostListOptions.NormalizePageSize(count, HostListOptions.Failures);

                DateTimeOffset to = DateTimeOffset.UtcNow;
                DateTimeOffset from = to - span;
                int requestedPage = HostListOptions.NormalizePage(page);
                int skip = HostListOptions.CalculateSkip(requestedPage, normalizedCount);
                var queryResult = await failureStore.QueryAsync(
                    new FailureEventQuery(
                        normalizedStationId,
                        from,
                        to,
                        skip,
                        normalizedCount,
                        normalizedState,
                        normalizedCategory,
                        normalizedMessage,
                        normalizedAdapterSerial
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
                    queryResult = await failureStore.QueryAsync(
                        new FailureEventQuery(
                            normalizedStationId,
                            from,
                            to,
                            skip,
                            normalizedCount,
                            normalizedState,
                            normalizedCategory,
                            normalizedMessage,
                            normalizedAdapterSerial
                        ),
                        ct
                    );
                }

                FailureEventView[] views = BuildPageViews(queryResult.Rows, stationDisplayNames, ct);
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

    private static FailureEventView[] BuildPageViews(
        FailureEvent[] failures,
        IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames,
        CancellationToken cancellationToken
    )
    {
        var views = new FailureEventView[failures.Length];
        for (int failureIndex = 0; failureIndex < failures.Length; failureIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            views[failureIndex] = ToView(
                in failures[failureIndex],
                StationDisplayLookup.Resolve(
                    stationDisplayNames,
                    failures[failureIndex].StationId,
                    failures[failureIndex].AdapterSerial
                )
            );
        }

        return views;
    }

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
