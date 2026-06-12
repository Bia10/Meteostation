namespace MeteoStation.Host.UiModels;

public readonly record struct AdapterStatusView(string Name, string Serial, bool IsConnected, int SensorsCount);
