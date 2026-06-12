using System;
using System.Collections.Generic;

namespace MeteoStation.Storage.Sqlite;

public sealed class StringPool
{
    private readonly Dictionary<string, string> _pool = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _lookup;
    private readonly System.Threading.Lock _lock = new();

    public StringPool()
    {
        _lookup = _pool.GetAlternateLookup<ReadOnlySpan<char>>();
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
            var s = new string(span);
            _pool.Add(s, s);
            return s;
        }
    }
}
