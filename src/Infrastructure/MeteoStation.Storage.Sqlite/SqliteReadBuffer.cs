namespace MeteoStation.Storage.Sqlite;

internal static class SqliteReadBuffer
{
    public static void EnsureCapacity<T>(ref T[] rows, int count)
    {
        if (count < rows.Length)
        {
            return;
        }

        Array.Resize(ref rows, rows.Length == 0 ? 4 : rows.Length * 2);
    }

    public static T[] Trim<T>(T[] rows, int count)
    {
        if (count == 0)
        {
            return [];
        }

        if (count == rows.Length)
        {
            return rows;
        }

        Array.Resize(ref rows, count);
        return rows;
    }
}
