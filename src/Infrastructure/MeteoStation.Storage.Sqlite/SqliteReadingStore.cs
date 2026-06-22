using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteReadingStore(SqliteConnectionFactory factory, SqliteSchemaInitializer schema) : IReadingStore
{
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

    public ValueTask<ProcessedWeatherReading[]> QueryChartAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int targetSamples,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        int limit = Math.Clamp(targetSamples, 2, SqliteQueryLimits.Maximum);
        int bucketCount = limit - 1;

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            stationId is null
                ? """
WITH ordered AS (
    SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms,
           NTILE($bucket_count) OVER (ORDER BY observed_at_utc ASC) AS chart_bucket,
           ROW_NUMBER() OVER (ORDER BY observed_at_utc DESC) AS newest_rank
    FROM weather_readings
    WHERE observed_at_utc >= $from AND observed_at_utc <= $to
),
sampled AS (
    SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms, newest_rank,
           ROW_NUMBER() OVER (PARTITION BY chart_bucket ORDER BY observed_at_utc ASC) AS bucket_rank
    FROM ordered
)
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM sampled
WHERE bucket_rank = 1 OR newest_rank = 1
ORDER BY observed_at_utc ASC
LIMIT $limit;
"""
                : """
WITH ordered AS (
    SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms,
           NTILE($bucket_count) OVER (ORDER BY observed_at_utc ASC) AS chart_bucket,
           ROW_NUMBER() OVER (ORDER BY observed_at_utc DESC) AS newest_rank
    FROM weather_readings
    WHERE station_id = $station_id AND observed_at_utc >= $from AND observed_at_utc <= $to
),
sampled AS (
    SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms, newest_rank,
           ROW_NUMBER() OVER (PARTITION BY chart_bucket ORDER BY observed_at_utc ASC) AS bucket_rank
    FROM ordered
)
SELECT station_id, location, elevation_m, adapter_serial, adapter_name, i2c_address, observed_at_utc, sample_index, temperature_c, humidity_percent, pressure_hpa, gas_resistance_ohms, dew_point_c, absolute_humidity_g_m3, gas_score_percent, pressure_trend_hpa_1h, fields, quality, is_warmup, read_duration_ms
FROM sampled
WHERE bucket_rank = 1 OR newest_rank = 1
ORDER BY observed_at_utc ASC
LIMIT $limit;
"""
        );
        if (stationId is not null)
        {
            command.Parameters.Add("$station_id", stationId);
        }
        command.Parameters.AddUtcIso("$from", fromUtc);
        command.Parameters.AddUtcIso("$to", toUtc);
        command.Parameters.Add("$bucket_count", bucketCount);
        command.Parameters.Add("$limit", limit);
        return ValueTask.FromResult<ProcessedWeatherReading[]>(ReadAll(command, limit, cancellationToken));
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
        using var command = connection.CreateCommand(
            """
SELECT pressure_hpa, observed_at_utc FROM weather_readings
WHERE station_id = $station_id
  AND observed_at_utc >= $from
  AND observed_at_utc <= $to
  AND (fields & 4) <> 0
ORDER BY ABS(strftime('%s', observed_at_utc) - $target_unix) ASC
LIMIT 1;
"""
        );
        command.Parameters.Add("$station_id", stationId);
        command.Parameters.AddUtcIso("$from", fromUtc);
        command.Parameters.AddUtcIso("$to", toUtc);
        command.Parameters.Add("$target_unix", targetTime.ToUnixTimeSeconds());

        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            double pressure = reader.GetDouble(0);
            DateTimeOffset observed = reader.GetDateTimeOffset(1);
            return ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>((pressure, observed));
        }

        return ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>(null);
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
        List<ProcessedWeatherReading> rows = capacity > 0 ? new(capacity) : [];
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(ReadRow(reader));
        }

        return [.. rows];
    }

    private ProcessedWeatherReading ReadRow(SqliteReader r)
    {
        var endpoint = new SensorEndpoint(
            r.GetPooledString(0, _pool),
            r.GetPooledString(1, _pool),
            r.GetColumnType(2) == SqliteType.Null ? null : r.GetDouble(2),
            r.GetPooledString(3, _pool),
            r.GetPooledString(4, _pool),
            (byte)r.GetInt(5),
            SensorKind.Bme680
        );

        return new ProcessedWeatherReading(
            endpoint,
            r.GetDateTimeOffset(6),
            r.GetInt64(7),
            r.GetDouble(8),
            r.GetDouble(9),
            r.GetDouble(10),
            r.GetDouble(11),
            r.GetDouble(12),
            r.GetDouble(13),
            r.GetDouble(14),
            r.GetColumnType(15) == SqliteType.Null ? null : r.GetDouble(15),
            (ReadingFieldFlags)r.GetInt(16),
            EnumStringCache.ParseReadingQuality(r.GetPooledString(17, _pool)),
            r.GetInt(18) != 0,
            r.GetDouble(19)
        );
    }
}
