using System.Collections.Concurrent;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public sealed class SensorAnomalyGate : ISensorAnomalyGate
{
    public static ISensorAnomalyGate Disabled { get; } = new DisabledSensorAnomalyGate();

    private static readonly SensorMetricSpec TemperatureSpec = new(
        "temperature",
        "C",
        TriggerDelta: 0.10,
        ReferenceWindow: TimeSpan.FromMinutes(2),
        MaximumSampleGap: TimeSpan.FromSeconds(30),
        MinimumBaselineSamples: 5,
        PersistentSampleCount: 3
    );

    private static readonly SensorMetricSpec HumiditySpec = new(
        "humidity",
        "%",
        TriggerDelta: 1.5,
        ReferenceWindow: TimeSpan.FromMinutes(2),
        MaximumSampleGap: TimeSpan.FromSeconds(30),
        MinimumBaselineSamples: 5,
        PersistentSampleCount: 3
    );

    private static readonly SensorMetricSpec PressureSpec = new(
        "pressure",
        "hPa",
        TriggerDelta: 0.35,
        ReferenceWindow: TimeSpan.FromMinutes(2),
        MaximumSampleGap: TimeSpan.FromSeconds(30),
        MinimumBaselineSamples: 5,
        PersistentSampleCount: 3
    );

    private readonly ConcurrentDictionary<string, StationSensorAnomalyState> _stations = new(StringComparer.Ordinal);

    public SensorAnomalyAssessment Assess(string stationId, in ProcessedWeatherReading reading)
    {
        if (reading.Quality is not ReadingQuality.Good || reading.IsWarmup)
        {
            return SensorAnomalyAssessment.Pass(reading.Quality);
        }

        var state = _stations.GetOrAdd(stationId, static _ => new StationSensorAnomalyState());
        return state.Assess(in reading);
    }

    private sealed class StationSensorAnomalyState
    {
        private readonly object _syncRoot = new();
        private readonly SensorMetricWindow _temperature = new(TemperatureSpec);
        private readonly SensorMetricWindow _humidity = new(HumiditySpec);
        private readonly SensorMetricWindow _pressure = new(PressureSpec);

        public SensorAnomalyAssessment Assess(in ProcessedWeatherReading reading)
        {
            lock (_syncRoot)
            {
                SensorMetricAnomaly? anomaly = CheckAnomaly(in reading);
                if (anomaly is not null)
                {
                    return new(ReadingQuality.Suspicious, anomaly.Value.FormatReason());
                }

                RecordBaseline(in reading);
                return SensorAnomalyAssessment.Pass(reading.Quality);
            }
        }

        private SensorMetricAnomaly? CheckAnomaly(in ProcessedWeatherReading reading)
        {
            if (
                reading.HasTemperature
                && _temperature.CheckAnomaly(reading.TemperatureC, reading.ObservedAtUtc) is SensorMetricAnomaly anomaly
            )
            {
                return anomaly;
            }

            if (
                reading.HasHumidity
                && _humidity.CheckAnomaly(reading.HumidityPercent, reading.ObservedAtUtc)
                    is SensorMetricAnomaly humidity
            )
            {
                return humidity;
            }

            if (
                reading.HasPressure
                && _pressure.CheckAnomaly(reading.PressureHPa, reading.ObservedAtUtc) is SensorMetricAnomaly pressure
            )
            {
                return pressure;
            }

            return null;
        }

        private void RecordBaseline(in ProcessedWeatherReading reading)
        {
            if (reading.HasTemperature)
            {
                _temperature.RecordBaseline(reading.TemperatureC, reading.ObservedAtUtc);
            }

            if (reading.HasHumidity)
            {
                _humidity.RecordBaseline(reading.HumidityPercent, reading.ObservedAtUtc);
            }

            if (reading.HasPressure)
            {
                _pressure.RecordBaseline(reading.PressureHPa, reading.ObservedAtUtc);
            }
        }
    }

    private sealed class SensorMetricWindow(SensorMetricSpec spec)
    {
        private readonly List<SensorMetricSample> _baseline = new(spec.MaximumBaselineSamples);
        private int _anomalyDirection;
        private int _anomalyCount;

        public SensorMetricAnomaly? CheckAnomaly(double value, DateTimeOffset observedAtUtc)
        {
            Prune(observedAtUtc);
            if (
                _baseline.Count < spec.MinimumBaselineSamples
                || observedAtUtc - _baseline[^1].ObservedAtUtc > spec.MaximumSampleGap
            )
            {
                ResetAnomalyStreak();
                return null;
            }

            double baseline = CalculateMedian();
            double delta = value - baseline;
            if (Math.Abs(delta) < spec.TriggerDelta)
            {
                ResetAnomalyStreak();
                return null;
            }

            int direction = delta < 0.0 ? -1 : 1;
            _anomalyCount = _anomalyDirection == direction ? _anomalyCount + 1 : 1;
            _anomalyDirection = direction;
            if (_anomalyCount >= spec.PersistentSampleCount)
            {
                _baseline.Clear();
                ResetAnomalyStreak();
                return null;
            }

            return new(spec, value, baseline, delta);
        }

        public void RecordBaseline(double value, DateTimeOffset observedAtUtc)
        {
            Prune(observedAtUtc);
            _baseline.Add(new(value, observedAtUtc));
            if (_baseline.Count > spec.MaximumBaselineSamples)
            {
                _baseline.RemoveRange(0, _baseline.Count - spec.MaximumBaselineSamples);
            }

            ResetAnomalyStreak();
        }

        private void Prune(DateTimeOffset observedAtUtc)
        {
            DateTimeOffset earliest = observedAtUtc - spec.ReferenceWindow;
            int removeCount = 0;
            while (removeCount < _baseline.Count && _baseline[removeCount].ObservedAtUtc < earliest)
            {
                removeCount++;
            }

            if (removeCount > 0)
            {
                _baseline.RemoveRange(0, removeCount);
            }
        }

        private double CalculateMedian()
        {
            Span<double> values = stackalloc double[spec.MaximumBaselineSamples];
            for (int i = 0; i < _baseline.Count; i++)
            {
                values[i] = _baseline[i].Value;
            }

            Span<double> sortedValues = values[.._baseline.Count];
            sortedValues.Sort();
            int middle = sortedValues.Length / 2;
            return sortedValues.Length % 2 == 0
                ? (sortedValues[middle - 1] + sortedValues[middle]) / 2.0
                : sortedValues[middle];
        }

        private void ResetAnomalyStreak()
        {
            _anomalyDirection = 0;
            _anomalyCount = 0;
        }
    }

    private readonly record struct SensorMetricSpec(
        string Name,
        string Unit,
        double TriggerDelta,
        TimeSpan ReferenceWindow,
        TimeSpan MaximumSampleGap,
        int MinimumBaselineSamples,
        int PersistentSampleCount,
        int MaximumBaselineSamples = 24
    );

    private readonly record struct SensorMetricSample(double Value, DateTimeOffset ObservedAtUtc);

    private readonly record struct SensorMetricAnomaly(
        SensorMetricSpec Spec,
        double Value,
        double Baseline,
        double Delta
    )
    {
        public string FormatReason() =>
            $"{Spec.Name} {Value:0.###} {Spec.Unit} is {Math.Abs(Delta):0.###} {Spec.Unit} away from recent baseline {Baseline:0.###} {Spec.Unit}";
    }

    private sealed class DisabledSensorAnomalyGate : ISensorAnomalyGate
    {
        public SensorAnomalyAssessment Assess(string stationId, in ProcessedWeatherReading reading) =>
            SensorAnomalyAssessment.Pass(reading.Quality);
    }
}
