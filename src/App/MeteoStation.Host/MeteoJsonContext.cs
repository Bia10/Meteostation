using System.Text.Json.Serialization;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host;

[JsonSerializable(typeof(AdapterStatusView[]))]
[JsonSerializable(typeof(StationLatestView[]))]
[JsonSerializable(typeof(AlertView[]))]
internal sealed partial class MeteoJsonContext : JsonSerializerContext;
