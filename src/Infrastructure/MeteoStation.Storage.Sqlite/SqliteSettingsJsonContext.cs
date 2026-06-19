using System.Text.Json;
using System.Text.Json.Serialization;
using MeteoStation.Configuration;

namespace MeteoStation.Storage.Sqlite;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(MeteoStationRuntimeSettings))]
internal sealed partial class SqliteSettingsJsonContext : JsonSerializerContext;
