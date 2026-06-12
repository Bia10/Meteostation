using System.Diagnostics.Metrics;

namespace MeteoStation.Observability;

public static class MeteoMeters
{
    public const string MeterName = "MeteoStation";
    public static readonly Meter Meter = new(MeterName);
    public static readonly Counter<long> Readings = Meter.CreateCounter<long>("meteostation_readings_total");
    public static readonly Counter<long> ReadFailures = Meter.CreateCounter<long>("meteostation_read_failures_total");
}
