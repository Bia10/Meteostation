using System;
using CsSqlite;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteConnectionFactory
{
    private readonly StorageOptions _options;
    private readonly string _databasePath;

    public SqliteConnectionFactory(IOptions<StorageOptions> options)
    {
        _options = options.Value;
        _databasePath = ExtractDatabasePath(_options.ConnectionString);
    }

    public SqliteConnection Create() => new(_databasePath);

    private static string ExtractDatabasePath(string connectionString)
    {
        if (string.IsNullOrEmpty(connectionString))
            return "meteostation.db";

        ReadOnlySpan<char> span = connectionString.AsSpan();
        while (!span.IsEmpty)
        {
            int nextSemicolon = span.IndexOf(';');
            ReadOnlySpan<char> part = nextSemicolon < 0 ? span : span[..nextSemicolon];
            part = part.Trim();
            if (part.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase))
            {
                return new string(part["Data Source=".Length..]);
            }
            if (nextSemicolon < 0)
            {
                break;
            }
            span = span[(nextSemicolon + 1)..];
        }
        return connectionString;
    }
}

public static class SqliteConnectionExtensions
{
    public static void OpenAndConfigure(this SqliteConnection connection)
    {
        connection.Open();
        using var cmd = connection.CreateCommand("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;");
        cmd.ExecuteNonQuery();
    }
}
