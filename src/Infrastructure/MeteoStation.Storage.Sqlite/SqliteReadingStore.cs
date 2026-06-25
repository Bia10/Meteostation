using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteReadingStore(SqliteConnectionFactory factory, SqliteSchemaInitializer schema) : IReadingStore
{
    private const int MaximumChartSamples = 1_802;
    private const int ChartSampleTargetChunkSize = 400;
    private readonly SqliteConnectionFactory _factory = factory;
    private readonly SqliteSchemaInitializer _schema = schema;
    private readonly StringPool _pool = new();

    public ValueTask InitializeAsync(CancellationToken cancellationToken) => _schema.InitializeAsync(cancellationToken);

    public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            """
INSERT INTO weather_readings
(station_id, location, elevation_m, adapter_serial, adapter_name, sensor_kind, i2c_address, observed_at_utc, sample_index,
 temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3,
 gas_score_percent, pressure_trend_hpa_1h, read_duration_ms, fields, is_warmup, quality)
VALUES
($station_id, $location, $elevation_m, $adapter_serial, $adapter_name, $sensor_kind, $i2c_address, $observed_at_utc, $sample_index,
 $temperature_c, $humidity_percent, $pressure_hpa, $gas_resistance_ohms, $dew_point_c, $absolute_humidity_g_m3,
 $gas_score_percent, $pressure_trend_hpa_1h, $read_duration_ms, $fields, $is_warmup, $quality);
"""
        );
        AddParameters(command, in reading);
        command.ExecuteNonQuery();
        return ValueTask.CompletedTask;
    }

    public ValueTask<ProcessedWeatherReading[]> GetLatestForAllStationsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            """
SELECT wr.station_id, wr.location, wr.elevation_m, wr.adapter_serial, wr.adapter_name, wr.i2c_address, wr.observed_at_utc, wr.sample_index, wr.temperature_c, wr.humidity_percent, wr.pressure_hpa, wr.gas_resistance_ohms, wr.dew_point_c, wr.absolute_humidity_g_m3, wr.gas_score_percent, wr.pressure_trend_hpa_1h, wr.fields, wr.quality, wr.is_warmup, wr.read_duration_ms
FROM weather_readings wr
JOIN (
    SELECT station_id, MAX(observed_at_utc) AS observed_at_utc
    FROM weather_readings
    GROUP BY station_id
) latest ON latest.station_id = wr.station_id AND latest.observed_at_utc = wr.observed_at_utc
ORDER BY wr.station_id;
"""
        );
        return ValueTask.FromResult<ProcessedWeatherReading[]>(ReadAll(command, 10, cancellationToken));
    }

    public ValueTask<ProcessedWeatherReading?> GetLatestAsync(string stationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            """
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
WHERE station_id = $station_id
ORDER BY observed_at_utc DESC
LIMIT 1;
"""
        );
        command.Parameters.Add("$station_id", stationId);
        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            return ValueTask.FromResult<ProcessedWeatherReading?>(ReadRow(reader));
        }
        return ValueTask.FromResult<ProcessedWeatherReading?>(null);
    }

    public ValueTask<ProcessedWeatherReading[]> QueryAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        int boundedLimit = SqliteQueryLimits.Clamp(limit);
        if (boundedLimit == 0)
        {
            return ValueTask.FromResult<ProcessedWeatherReading[]>([]);
        }

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            stationId is null
                ? """
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
WHERE observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC
LIMIT $limit;
"""
                : """
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
WHERE station_id = $station_id AND observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC
LIMIT $limit;
"""
        );
        if (stationId is not null)
        {
            command.Parameters.Add("$station_id", stationId);
        }
        command.Parameters.AddUtcIso("$from", fromUtc);
        command.Parameters.AddUtcIso("$to", toUtc);
        command.Parameters.Add("$limit", boundedLimit);
        return ValueTask.FromResult<ProcessedWeatherReading[]>(ReadAll(command, boundedLimit, cancellationToken));
    }

    public ValueTask<ReadingQueryResult> QueryAsync(ReadingQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int boundedSkip = Math.Max(0, query.Skip);
        int boundedLimit = SqliteQueryLimits.Clamp(query.Limit);
        string whereClause = BuildReadingWhereClause(in query);

        using var connection = _factory.CreateOpen();
        using var countCommand = connection.CreateCommand(
            string.Create(CultureInfo.InvariantCulture, $"SELECT COUNT(*) FROM weather_readings {whereClause};")
        );
        AddReadingQueryParameters(countCommand, in query);
        int totalCount = ReadCount(countCommand, cancellationToken);
        if (totalCount == 0 || boundedLimit == 0)
        {
            return ValueTask.FromResult(new ReadingQueryResult([], totalCount));
        }

        using var queryCommand = connection.CreateCommand(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
{whereClause}
ORDER BY observed_at_utc DESC
LIMIT $limit OFFSET $skip;
"""
            )
        );
        AddReadingQueryParameters(queryCommand, in query);
        queryCommand.Parameters.Add("$limit", boundedLimit);
        queryCommand.Parameters.Add("$skip", boundedSkip);

        var rows = ReadAll(queryCommand, Math.Min(boundedLimit, totalCount), cancellationToken);
        return ValueTask.FromResult(new ReadingQueryResult(rows, totalCount));
    }

    public ValueTask<ProcessedWeatherReading[]> QueryChartAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int targetSamples,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        int limit = Math.Clamp(targetSamples, 2, MaximumChartSamples);

        using var connection = _factory.CreateOpen();
        if (!HasMoreChartRowsThanLimit(connection, stationId, fromUtc, toUtc, limit, cancellationToken))
        {
            return ValueTask.FromResult(ReadChartRows(connection, stationId, fromUtc, toUtc, limit, cancellationToken));
        }

        return ValueTask.FromResult(
            ReadChartSampledRows(connection, stationId, fromUtc, toUtc, limit, cancellationToken)
        );
    }

    private static bool HasMoreChartRowsThanLimit(
        SqliteConnection connection,
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    )
    {
        using var command = connection.CreateCommand(
            stationId is null
                ? """
SELECT 1
FROM weather_readings
WHERE observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc ASC, id ASC
LIMIT 1 OFFSET $limit;
"""
                : """
SELECT 1
FROM weather_readings
WHERE station_id = $station_id AND observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc ASC, id ASC
LIMIT 1 OFFSET $limit;
"""
        );
        AddChartRangeParameters(command, stationId, fromUtc, toUtc);
        command.Parameters.Add("$limit", limit);
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        return reader.Read();
    }

    private ProcessedWeatherReading[] ReadChartRows(
        SqliteConnection connection,
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int capacity,
        CancellationToken cancellationToken
    )
    {
        using var command = connection.CreateCommand(
            stationId is null
                ? """
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
WHERE observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc ASC, id ASC
LIMIT $limit;
"""
                : """
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
WHERE station_id = $station_id AND observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc ASC, id ASC
LIMIT $limit;
"""
        );
        AddChartRangeParameters(command, stationId, fromUtc, toUtc);
        command.Parameters.Add("$limit", capacity);
        return ReadAll(command, capacity, cancellationToken);
    }

    private ProcessedWeatherReading[] ReadChartSampledRows(
        SqliteConnection connection,
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var rows = new ProcessedWeatherReading[limit];
        Span<long> selectedIds = stackalloc long[limit];
        int selectedCount = 0;
        int bucketCount = limit - 1;
        long fromTicks = fromUtc.UtcTicks;
        long rangeTicks = Math.Max(0L, toUtc.UtcTicks - fromTicks);

        for (int bucketIndex = 0; bucketIndex < bucketCount; bucketIndex += ChartSampleTargetChunkSize)
        {
            int chunkCount = Math.Min(ChartSampleTargetChunkSize, bucketCount - bucketIndex);
            ReadChartSampleTargetRows(
                connection,
                stationId,
                fromTicks,
                rangeTicks,
                bucketCount,
                bucketIndex,
                chunkCount,
                toUtc,
                rows,
                selectedIds,
                ref selectedCount,
                cancellationToken
            );
        }

        using var latestCommand = connection.CreateCommand(
            stationId is null
                ? """
SELECT id, station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
WHERE observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC, id DESC
LIMIT 1;
"""
                : """
SELECT id, station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM weather_readings
WHERE station_id = $station_id AND observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC, id DESC
LIMIT 1;
"""
        );
        AddChartRangeParameters(latestCommand, stationId, fromUtc, toUtc);
        TryAddChartRow(latestCommand, rows, selectedIds, ref selectedCount, cancellationToken);

        return SqliteReadBuffer.Trim(rows, selectedCount);
    }

    private void ReadChartSampleTargetRows(
        SqliteConnection connection,
        string? stationId,
        long fromTicks,
        long rangeTicks,
        int bucketCount,
        int bucketStart,
        int targetCount,
        DateTimeOffset toUtc,
        ProcessedWeatherReading[] rows,
        Span<long> selectedIds,
        ref int selectedCount,
        CancellationToken cancellationToken
    )
    {
        var sql = new StringBuilder("WITH targets(target) AS (VALUES ");
        for (int targetIndex = 0; targetIndex < targetCount; targetIndex++)
        {
            if (targetIndex > 0)
            {
                sql.Append(',');
            }

            sql.Append("($target_");
            sql.Append(targetIndex);
            sql.Append(')');
        }

        sql.Append(
            stationId is null
                ? """
),
selected(id) AS (
    SELECT (
        SELECT wr.id
        FROM weather_readings wr
        WHERE wr.observed_at_utc >= targets.target AND wr.observed_at_utc <= $to
        ORDER BY wr.observed_at_utc ASC, wr.id ASC
        LIMIT 1
    )
    FROM targets
)
SELECT wr.id, wr.station_id, wr.location, wr.elevation_m, wr.adapter_serial, wr.adapter_name, wr.i2c_address, wr.observed_at_utc, wr.sample_index, wr.temperature_c, wr.humidity_percent, wr.pressure_hpa, wr.gas_resistance_ohms, wr.dew_point_c, wr.absolute_humidity_g_m3, wr.gas_score_percent, wr.pressure_trend_hpa_1h, wr.fields, wr.quality, wr.is_warmup, wr.read_duration_ms
FROM weather_readings wr
JOIN (SELECT DISTINCT id FROM selected WHERE id IS NOT NULL) selected ON selected.id = wr.id
ORDER BY wr.observed_at_utc ASC, wr.id ASC;
"""
                : """
),
selected(id) AS (
    SELECT (
        SELECT wr.id
        FROM weather_readings wr
        WHERE wr.station_id = $station_id AND wr.observed_at_utc >= targets.target AND wr.observed_at_utc <= $to
        ORDER BY wr.observed_at_utc ASC, wr.id ASC
        LIMIT 1
    )
    FROM targets
)
SELECT wr.id, wr.station_id, wr.location, wr.elevation_m, wr.adapter_serial, wr.adapter_name, wr.i2c_address, wr.observed_at_utc, wr.sample_index, wr.temperature_c, wr.humidity_percent, wr.pressure_hpa, wr.gas_resistance_ohms, wr.dew_point_c, wr.absolute_humidity_g_m3, wr.gas_score_percent, wr.pressure_trend_hpa_1h, wr.fields, wr.quality, wr.is_warmup, wr.read_duration_ms
FROM weather_readings wr
JOIN (SELECT DISTINCT id FROM selected WHERE id IS NOT NULL) selected ON selected.id = wr.id
ORDER BY wr.observed_at_utc ASC, wr.id ASC;
"""
        );

        using var command = connection.CreateCommand(sql.ToString());
        if (stationId is not null)
        {
            command.Parameters.Add("$station_id", stationId);
        }

        command.Parameters.AddUtcIso("$to", toUtc);
        for (int targetIndex = 0; targetIndex < targetCount; targetIndex++)
        {
            int bucketIndex = bucketStart + targetIndex;
            long targetTicks = fromTicks + (long)(rangeTicks * ((double)bucketIndex / bucketCount));
            command.Parameters.Add(
                string.Create(CultureInfo.InvariantCulture, $"$target_{targetIndex}"),
                new DateTimeOffset(targetTicks, TimeSpan.Zero).UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            );
        }

        AddChartRows(command, rows, selectedIds, ref selectedCount, cancellationToken);
    }

    private static void AddChartRangeParameters(
        SqliteCommand command,
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc
    )
    {
        if (stationId is not null)
        {
            command.Parameters.Add("$station_id", stationId);
        }

        command.Parameters.AddUtcIso("$from", fromUtc);
        command.Parameters.AddUtcIso("$to", toUtc);
    }

    private void AddChartRows(
        SqliteCommand command,
        ProcessedWeatherReading[] rows,
        Span<long> selectedIds,
        ref int selectedCount,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            TryAddChartRow(reader, rows, selectedIds, ref selectedCount);
        }
    }

    private bool TryAddChartRow(
        SqliteCommand command,
        ProcessedWeatherReading[] rows,
        Span<long> selectedIds,
        ref int selectedCount,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        return reader.Read() && TryAddChartRow(reader, rows, selectedIds, ref selectedCount);
    }

    private bool TryAddChartRow(
        SqliteReader reader,
        ProcessedWeatherReading[] rows,
        Span<long> selectedIds,
        ref int selectedCount
    )
    {
        long id = reader.GetInt64(0);
        for (int i = 0; i < selectedCount; i++)
        {
            if (selectedIds[i] == id)
            {
                return false;
            }
        }

        selectedIds[selectedCount] = id;
        rows[selectedCount] = ReadRow(reader, 1);
        selectedCount++;
        return true;
    }

    public ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
        string stationId,
        DateTimeOffset targetTime,
        TimeSpan maxDifference,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        DateTimeOffset fromUtc = targetTime - maxDifference;
        DateTimeOffset toUtc = targetTime + maxDifference;

        using var connection = _factory.CreateOpen();
        var before = ReadClosestPressureCandidate(
            connection,
            """
SELECT pressure_hpa, observed_at_utc FROM weather_readings
WHERE station_id = $station_id
  AND observed_at_utc >= $from
  AND observed_at_utc <= $to
  AND (fields & 4) <> 0
ORDER BY observed_at_utc DESC
LIMIT 1;
""",
            stationId,
            fromUtc,
            targetTime
        );
        var after = ReadClosestPressureCandidate(
            connection,
            """
SELECT pressure_hpa, observed_at_utc FROM weather_readings
WHERE station_id = $station_id
  AND observed_at_utc >= $from
  AND observed_at_utc <= $to
  AND (fields & 4) <> 0
ORDER BY observed_at_utc ASC
LIMIT 1;
""",
            stationId,
            targetTime,
            toUtc
        );

        if (before is null)
        {
            return ValueTask.FromResult(after);
        }

        if (after is null)
        {
            return ValueTask.FromResult(before);
        }

        TimeSpan beforeDelta = (targetTime - before.Value.ObservedAtUtc).Duration();
        TimeSpan afterDelta = (after.Value.ObservedAtUtc - targetTime).Duration();
        return ValueTask.FromResult(beforeDelta <= afterDelta ? before : after);
    }

    private static void AddParameters(SqliteCommand command, in ProcessedWeatherReading reading)
    {
        var parameters = command.Parameters;
        parameters.Add("$station_id", reading.Endpoint.StationId);
        parameters.Add("$location", reading.Endpoint.Location);
        parameters.AddOptionalDouble("$elevation_m", reading.Endpoint.ElevationM);
        parameters.Add("$adapter_serial", reading.Endpoint.AdapterSerial);
        parameters.Add("$adapter_name", reading.Endpoint.AdapterName);
        parameters.Add("$sensor_kind", reading.Endpoint.Kind.ToCachedString());
        parameters.Add("$i2c_address", reading.Endpoint.I2cAddress);
        parameters.AddUtcIso("$observed_at_utc", reading.ObservedAtUtc);
        parameters.Add("$sample_index", reading.SampleIndex);
        parameters.Add("$temperature_c", reading.TemperatureC);
        parameters.Add("$humidity_percent", reading.HumidityPercent);
        parameters.Add("$pressure_hpa", reading.PressureHPa);
        parameters.Add("$gas_resistance_ohms", reading.GasResistanceOhms);
        parameters.Add("$dew_point_c", reading.DewPointC);
        parameters.Add("$absolute_humidity_g_m3", reading.AbsoluteHumidityGM3);
        parameters.Add("$gas_score_percent", reading.GasScorePercent);
        parameters.AddOptionalDouble("$pressure_trend_hpa_1h", reading.PressureTrendHPa1h);
        parameters.Add("$read_duration_ms", reading.ReadDurationMs);
        parameters.Add("$fields", (int)reading.Fields);
        parameters.Add("$is_warmup", reading.IsWarmup ? 1 : 0);
        parameters.Add("$quality", reading.Quality.ToCachedString());
    }

    private ProcessedWeatherReading[] ReadAll(SqliteCommand command, int capacity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        var rows = capacity > 0 ? new ProcessedWeatherReading[capacity] : [];
        int count = 0;

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            SqliteReadBuffer.EnsureCapacity(ref rows, count);
            rows[count++] = ReadRow(reader);
        }

        return SqliteReadBuffer.Trim(rows, count);
    }

    private static int ReadCount(SqliteCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetInt(0) : 0;
    }

    private static string BuildReadingWhereClause(in ReadingQuery query)
    {
        var where = new StringBuilder("WHERE ");
        if (HasStationFilter(query.StationId))
        {
            where.Append("station_id = $station_id AND ");
        }

        where.Append("observed_at_utc >= $from AND observed_at_utc <= $to");
        if (query.Quality is not null)
        {
            where.Append(" AND quality = $quality");
        }

        AppendMetricFilter(
            where,
            ReadingFieldFlags.Temperature,
            "temperature_c",
            "$min_temperature_c",
            "$max_temperature_c",
            query.MinTemperatureC,
            query.MaxTemperatureC
        );
        AppendMetricFilter(
            where,
            ReadingFieldFlags.Humidity,
            "humidity_percent",
            "$min_humidity_percent",
            "$max_humidity_percent",
            query.MinHumidityPercent,
            query.MaxHumidityPercent
        );
        AppendMetricFilter(
            where,
            ReadingFieldFlags.Pressure,
            "pressure_hpa",
            "$min_pressure_hpa",
            "$max_pressure_hpa",
            query.MinPressureHPa,
            query.MaxPressureHPa
        );
        AppendMetricFilter(
            where,
            ReadingFieldFlags.GasResistance,
            "gas_resistance_ohms",
            "$min_gas_resistance_ohms",
            "$max_gas_resistance_ohms",
            query.MinGasResistanceOhms,
            query.MaxGasResistanceOhms
        );

        return where.ToString();
    }

    private static bool HasStationFilter(string? stationId) => !string.IsNullOrWhiteSpace(stationId);

    private static void AppendMetricFilter(
        StringBuilder where,
        ReadingFieldFlags flag,
        string columnName,
        string minParameterName,
        string maxParameterName,
        double? min,
        double? max
    )
    {
        if (min is null && max is null)
        {
            return;
        }

        where.Append(" AND (fields & ");
        where.Append((int)flag);
        where.Append(") <> 0");
        if (min is not null)
        {
            where.Append(" AND ");
            where.Append(columnName);
            where.Append(" >= ");
            where.Append(minParameterName);
        }

        if (max is not null)
        {
            where.Append(" AND ");
            where.Append(columnName);
            where.Append(" <= ");
            where.Append(maxParameterName);
        }
    }

    private static void AddReadingQueryParameters(SqliteCommand command, in ReadingQuery query)
    {
        var parameters = command.Parameters;
        if (HasStationFilter(query.StationId))
        {
            parameters.Add("$station_id", query.StationId!);
        }

        parameters.AddUtcIso("$from", query.FromUtc);
        parameters.AddUtcIso("$to", query.ToUtc);
        if (query.Quality is ReadingQuality quality)
        {
            parameters.Add("$quality", quality.ToCachedString());
        }

        parameters.AddOptionalDouble("$min_temperature_c", query.MinTemperatureC);
        parameters.AddOptionalDouble("$max_temperature_c", query.MaxTemperatureC);
        parameters.AddOptionalDouble("$min_humidity_percent", query.MinHumidityPercent);
        parameters.AddOptionalDouble("$max_humidity_percent", query.MaxHumidityPercent);
        parameters.AddOptionalDouble("$min_pressure_hpa", query.MinPressureHPa);
        parameters.AddOptionalDouble("$max_pressure_hpa", query.MaxPressureHPa);
        parameters.AddOptionalDouble("$min_gas_resistance_ohms", query.MinGasResistanceOhms);
        parameters.AddOptionalDouble("$max_gas_resistance_ohms", query.MaxGasResistanceOhms);
    }

    private static (double PressureHPa, DateTimeOffset ObservedAtUtc)? ReadClosestPressureCandidate(
        SqliteConnection connection,
        string sql,
        string stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc
    )
    {
        using var command = connection.CreateCommand(sql);
        command.Parameters.Add("$station_id", stationId);
        command.Parameters.AddUtcIso("$from", fromUtc);
        command.Parameters.AddUtcIso("$to", toUtc);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return (reader.GetDouble(0), reader.GetDateTimeOffset(1));
    }

    private ProcessedWeatherReading ReadRow(SqliteReader r, int offset = 0)
    {
        var endpoint = new SensorEndpoint(
            r.GetPooledString(offset, _pool),
            r.GetPooledString(offset + 1, _pool),
            r.GetColumnType(offset + 2) == SqliteType.Null ? null : r.GetDouble(offset + 2),
            r.GetPooledString(offset + 3, _pool),
            r.GetPooledString(offset + 4, _pool),
            (byte)r.GetInt(offset + 5),
            SensorKind.Bme680
        );

        return new ProcessedWeatherReading(
            endpoint,
            r.GetDateTimeOffset(offset + 6),
            r.GetInt64(offset + 7),
            r.GetDouble(offset + 8),
            r.GetDouble(offset + 9),
            r.GetDouble(offset + 10),
            r.GetDouble(offset + 11),
            r.GetDouble(offset + 12),
            r.GetDouble(offset + 13),
            r.GetDouble(offset + 14),
            r.GetColumnType(offset + 15) == SqliteType.Null ? null : r.GetDouble(offset + 15),
            (ReadingFieldFlags)r.GetInt(offset + 16),
            EnumStringCache.ParseReadingQuality(r.GetPooledString(offset + 17, _pool)),
            r.GetInt(offset + 18) != 0,
            r.GetDouble(offset + 19)
        );
    }
}
