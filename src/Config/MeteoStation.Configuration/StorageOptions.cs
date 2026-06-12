namespace MeteoStation.Configuration;

public sealed class StorageOptions
{
    public string ConnectionString { get; set; } = "Data Source=meteostation.db";
    public string JsonlFallbackPath { get; set; } = "fallback-readings.jsonl";
    public int RetentionDays { get; set; } = 365;
}
