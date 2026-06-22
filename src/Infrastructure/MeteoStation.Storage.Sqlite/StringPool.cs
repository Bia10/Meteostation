using System;
using System.Collections.Generic;

namespace MeteoStation.Storage.Sqlite;

public sealed class StringPool
{
    public const int DefaultMaximumRetainedEntries = 4096;

    private readonly Dictionary<string, string> _pool = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _lookup;
    private readonly System.Threading.Lock _lock = new();
    private readonly int _maximumRetainedEntries;

    public StringPool(int maximumRetainedEntries = DefaultMaximumRetainedEntries)
    {
        _maximumRetainedEntries = Math.Max(0, maximumRetainedEntries);
        _lookup = _pool.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    internal int RetainedCount
    {
        get
        {
            lock (_lock)
            {
                return _pool.Count;
            }
        }
    }

    public string GetOrAdd(ReadOnlySpan<char> span)
    {
        if (span.IsEmpty)
        {
            return string.Empty;
        }

        lock (_lock)
        {
            if (_lookup.TryGetValue(span, out var existing))
            {
                return existing;
            }

            if (_pool.Count >= _maximumRetainedEntries)
            {
                return new string(span);
            }

            var s = new string(span);
            _pool.Add(s, s);
            return s;
        }
    }
}
