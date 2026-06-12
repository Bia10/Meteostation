using System;
using System.Buffers;
using System.Globalization;
using CsSqlite;

namespace MeteoStation.Storage.Sqlite;

public static class SqliteDataReaderExtensions
{
    public static string GetPooledString(this SqliteReader reader, int ordinal, StringPool pool)
    {
        if (reader.GetColumnType(ordinal) == SqliteType.Null)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[256];
        if (reader.TryGetString(ordinal, buffer, out int charsWritten))
        {
            return pool.GetOrAdd(buffer[..charsWritten]);
        }

        int bufferSize = 1024;
        while (bufferSize <= 65536)
        {
            char[] rented = ArrayPool<char>.Shared.Rent(bufferSize);
            try
            {
                if (reader.TryGetString(ordinal, rented, out charsWritten))
                {
                    return pool.GetOrAdd(rented.AsSpan(0, charsWritten));
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
            bufferSize *= 4;
        }

        return pool.GetOrAdd(reader.GetString(ordinal));
    }

    public static string? GetPooledStringOrNull(this SqliteReader reader, int ordinal, StringPool pool)
    {
        if (reader.GetColumnType(ordinal) == SqliteType.Null)
        {
            return null;
        }

        Span<char> buffer = stackalloc char[256];
        if (reader.TryGetString(ordinal, buffer, out int charsWritten))
        {
            return pool.GetOrAdd(buffer[..charsWritten]);
        }

        int bufferSize = 1024;
        while (bufferSize <= 65536)
        {
            char[] rented = ArrayPool<char>.Shared.Rent(bufferSize);
            try
            {
                if (reader.TryGetString(ordinal, rented, out charsWritten))
                {
                    return pool.GetOrAdd(rented.AsSpan(0, charsWritten));
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
            bufferSize *= 4;
        }

        return pool.GetOrAdd(reader.GetString(ordinal));
    }

    public static DateTimeOffset GetDateTimeOffset(this SqliteReader reader, int ordinal)
    {
        if (reader.GetColumnType(ordinal) == SqliteType.Null)
        {
            return DateTimeOffset.MinValue;
        }

        Span<char> buffer = stackalloc char[128];
        if (reader.TryGetString(ordinal, buffer, out int charsWritten))
        {
            return DateTimeOffset.Parse(
                buffer[..charsWritten],
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal
            );
        }

        return DateTimeOffset.Parse(
            reader.GetString(ordinal),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal
        );
    }

    public static DateTimeOffset? GetDateTimeOffsetOrNull(this SqliteReader reader, int ordinal)
    {
        if (reader.GetColumnType(ordinal) == SqliteType.Null)
        {
            return null;
        }

        Span<char> buffer = stackalloc char[128];
        if (reader.TryGetString(ordinal, buffer, out int charsWritten))
        {
            return DateTimeOffset.Parse(
                buffer[..charsWritten],
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal
            );
        }

        return DateTimeOffset.Parse(
            reader.GetString(ordinal),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal
        );
    }
}
