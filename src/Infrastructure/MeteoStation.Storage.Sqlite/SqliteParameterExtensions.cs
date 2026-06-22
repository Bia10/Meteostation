using System.Globalization;
using CsSqlite;

namespace MeteoStation.Storage.Sqlite;

internal static class SqliteParameterExtensions
{
    public static void AddUtcIso(this SqliteParameters parameters, string name, DateTimeOffset value) =>
        parameters.Add(name, value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));

    public static void AddOptionalUtcIso(this SqliteParameters parameters, string name, DateTimeOffset? value)
    {
        if (value is DateTimeOffset concreteValue)
        {
            parameters.AddUtcIso(name, concreteValue);
        }
    }

    public static void AddOptionalText(this SqliteParameters parameters, string name, string? value)
    {
        if (value is not null)
        {
            parameters.Add(name, value);
        }
    }

    public static void AddOptionalDouble(this SqliteParameters parameters, string name, double? value)
    {
        if (value is double concreteValue)
        {
            parameters.Add(name, concreteValue);
        }
    }
}
