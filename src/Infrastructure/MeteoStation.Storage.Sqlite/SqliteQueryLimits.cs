namespace MeteoStation.Storage.Sqlite;

internal static class SqliteQueryLimits
{
    public const int Maximum = 12_000;

    public static int Clamp(int limit) => Math.Clamp(limit, 0, Maximum);
}
