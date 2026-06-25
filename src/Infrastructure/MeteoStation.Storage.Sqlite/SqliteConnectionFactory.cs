using System.Globalization;
using CsSqlite;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteConnectionFactory(
    IOptions<StorageOptions> options,
    MeteoStationPathContext? pathContext = null
)
{
    private readonly SqliteConnectionSettings _settings = SqliteConnectionSettings.Parse(
        options.Value.ConnectionString,
        pathContext?.DataRootPath
    );
    private readonly System.Threading.Lock _databaseDirectoryInitializationLock = new();
    private readonly System.Threading.Lock _journalModeInitializationLock = new();
    private bool _databaseDirectoryEnsured;
    private bool _journalModeInitialized;

    public SqliteConnection Create()
    {
        EnsureDatabaseDirectoryExists();
        return new(_settings.DatabasePath);
    }

    public SqliteConnection CreateOpen()
    {
        var connection = Create();
        try
        {
            connection.OpenAndConfigure(_settings.Pragmas with { JournalModeCommandText = null });
            EnsureJournalModeConfigured(connection);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private void EnsureJournalModeConfigured(SqliteConnection connection)
    {
        if (_settings.Pragmas.JournalModeCommandText is null)
        {
            return;
        }

        lock (_journalModeInitializationLock)
        {
            if (_journalModeInitialized)
            {
                return;
            }

            using var journalModeCommand = connection.CreateCommand(_settings.Pragmas.JournalModeCommandText);
            journalModeCommand.ExecuteNonQuery();
            _journalModeInitialized = true;
        }
    }

    private void EnsureDatabaseDirectoryExists()
    {
        if (
            string.Equals(_settings.DatabasePath, ":memory:", StringComparison.OrdinalIgnoreCase)
            || _settings.DatabasePath.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        if (Volatile.Read(ref _databaseDirectoryEnsured))
        {
            return;
        }

        lock (_databaseDirectoryInitializationLock)
        {
            if (_databaseDirectoryEnsured)
            {
                return;
            }

            string? databaseDirectoryPath = Path.GetDirectoryName(_settings.DatabasePath);
            if (!string.IsNullOrWhiteSpace(databaseDirectoryPath))
            {
                Directory.CreateDirectory(databaseDirectoryPath);
            }

            Volatile.Write(ref _databaseDirectoryEnsured, true);
        }
    }
}

internal readonly record struct SqliteConnectionSettings(string DatabasePath, SqliteConnectionPragmas Pragmas)
{
    public static SqliteConnectionSettings Parse(string connectionString, string? dataRootPath)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return new(ResolveDatabasePath("meteostation.db", dataRootPath), SqliteConnectionPragmas.Default);
        }

        string? databasePath = null;
        string? journalMode = null;
        int busyTimeoutMs = SqliteConnectionPragmas.DefaultBusyTimeoutMs;
        bool containsConnectionStringToken = false;

        ReadOnlySpan<char> span = connectionString.AsSpan();
        while (!span.IsEmpty)
        {
            int nextSemicolon = FindConnectionStringSeparator(span);
            ReadOnlySpan<char> part = nextSemicolon < 0 ? span : span[..nextSemicolon];
            part = part.Trim();

            if (!part.IsEmpty)
            {
                int equalsIndex = part.IndexOf('=');
                if (equalsIndex > 0)
                {
                    containsConnectionStringToken = true;
                    ReadOnlySpan<char> key = part[..equalsIndex].Trim();
                    ReadOnlySpan<char> value = part[(equalsIndex + 1)..].Trim();

                    if (IsDataSourceKey(key))
                    {
                        databasePath = Unquote(value);
                    }
                    else if (IsBusyTimeoutKey(key))
                    {
                        busyTimeoutMs = ParseBusyTimeout(value);
                    }
                    else if (IsJournalModeKey(key))
                    {
                        journalMode = ParseJournalMode(value);
                    }
                }
            }

            if (nextSemicolon < 0)
            {
                break;
            }

            span = span[(nextSemicolon + 1)..];
        }

        if (string.IsNullOrWhiteSpace(databasePath))
        {
            string trimmed = Unquote(connectionString.AsSpan().Trim());
            if (!containsConnectionStringToken && !string.IsNullOrWhiteSpace(trimmed))
            {
                databasePath = trimmed;
            }
            else
            {
                throw new ArgumentException(
                    "SQLite storage connection string must include 'Data Source=' or 'Filename=' when using key/value settings.",
                    nameof(connectionString)
                );
            }
        }

        return new(
            ResolveDatabasePath(databasePath, dataRootPath),
            SqliteConnectionPragmas.Create(busyTimeoutMs, journalMode)
        );
    }

    private static bool IsDataSourceKey(ReadOnlySpan<char> key) =>
        key.Equals("Data Source", StringComparison.OrdinalIgnoreCase)
        || key.Equals("DataSource", StringComparison.OrdinalIgnoreCase)
        || key.Equals("Filename", StringComparison.OrdinalIgnoreCase);

    private static bool IsBusyTimeoutKey(ReadOnlySpan<char> key) =>
        key.Equals("Busy Timeout", StringComparison.OrdinalIgnoreCase)
        || key.Equals("BusyTimeout", StringComparison.OrdinalIgnoreCase);

    private static bool IsJournalModeKey(ReadOnlySpan<char> key) =>
        key.Equals("Journal Mode", StringComparison.OrdinalIgnoreCase)
        || key.Equals("JournalMode", StringComparison.OrdinalIgnoreCase);

    private static int ParseBusyTimeout(ReadOnlySpan<char> value)
    {
        string text = Unquote(value);
        if (
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int busyTimeoutMs)
            && busyTimeoutMs >= 0
        )
        {
            return busyTimeoutMs;
        }

        throw new ArgumentException(
            $"SQLite busy timeout must be a non-negative integer. Received '{text}'.",
            nameof(value)
        );
    }

    private static string ParseJournalMode(ReadOnlySpan<char> value)
    {
        string journalMode = Unquote(value).ToUpperInvariant();
        return journalMode switch
        {
            "DELETE" or "TRUNCATE" or "PERSIST" or "MEMORY" or "WAL" or "OFF" => journalMode,
            _ => throw new ArgumentException(
                $"SQLite journal mode '{journalMode}' is not supported by the storage factory.",
                nameof(value)
            ),
        };
    }

    private static string Unquote(ReadOnlySpan<char> value)
    {
        if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
        {
            char quote = value[0];
            value = value[1..^1];
            string unquoted = new(value);
            return quote == '"'
                ? unquoted.Replace("\"\"", "\"", StringComparison.Ordinal)
                : unquoted.Replace("''", "'", StringComparison.Ordinal);
        }

        return new string(value);
    }

    private static int FindConnectionStringSeparator(ReadOnlySpan<char> span)
    {
        char quote = '\0';
        for (int index = 0; index < span.Length; index++)
        {
            char current = span[index];
            if (quote == '\0')
            {
                if (current is '"' or '\'')
                {
                    quote = current;
                    continue;
                }

                if (current == ';')
                {
                    return index;
                }

                continue;
            }

            if (current != quote)
            {
                continue;
            }

            if (index + 1 < span.Length && span[index + 1] == quote)
            {
                index++;
                continue;
            }

            quote = '\0';
        }

        return -1;
    }

    private static string ResolveDatabasePath(string databasePath, string? dataRootPath)
    {
        if (
            string.Equals(databasePath, ":memory:", StringComparison.OrdinalIgnoreCase)
            || databasePath.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
        )
        {
            return databasePath;
        }

        string resolvedDataRootPath = string.IsNullOrWhiteSpace(dataRootPath)
            ? Directory.GetCurrentDirectory()
            : dataRootPath;
        return MeteoStationPathResolver.ResolvePath(databasePath, resolvedDataRootPath);
    }
}

internal readonly record struct SqliteConnectionPragmas(string BusyTimeoutCommandText, string? JournalModeCommandText)
{
    public const int DefaultBusyTimeoutMs = 5_000;

    public static SqliteConnectionPragmas Default { get; } = Create(DefaultBusyTimeoutMs, journalMode: null);

    public static SqliteConnectionPragmas Create(int busyTimeoutMs, string? journalMode) =>
        new(
            string.Create(CultureInfo.InvariantCulture, $"PRAGMA busy_timeout={busyTimeoutMs};"),
            journalMode is null
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"PRAGMA journal_mode={journalMode};")
        );
}

public static class SqliteConnectionExtensions
{
    public static void OpenAndConfigure(this SqliteConnection connection)
    {
        OpenAndConfigure(connection, SqliteConnectionPragmas.Default);
    }

    internal static void OpenAndConfigure(this SqliteConnection connection, SqliteConnectionPragmas pragmas)
    {
        connection.Open();
        using var busyTimeoutCommand = connection.CreateCommand(pragmas.BusyTimeoutCommandText);
        busyTimeoutCommand.ExecuteNonQuery();

        if (pragmas.JournalModeCommandText is not null)
        {
            using var journalModeCommand = connection.CreateCommand(pragmas.JournalModeCommandText);
            journalModeCommand.ExecuteNonQuery();
        }
    }
}
