namespace MeteoStation.Abstractions.Hardware;

public readonly record struct SensorReadError(string Message, bool IsTransient);
