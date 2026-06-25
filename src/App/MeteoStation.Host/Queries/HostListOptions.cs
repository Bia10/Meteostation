namespace MeteoStation.Host.Queries;

public readonly record struct PageSizeOptions(int Default, int[] Supported);

public static class HostListOptions
{
    public static readonly PageSizeOptions Alerts = new(50, [10, 25, 50, 100, 250, 500]);
    public static readonly PageSizeOptions History = new(50, [10, 25, 50, 100, 250, 500]);
    public static readonly PageSizeOptions Failures = new(100, [25, 50, 100, 250, 500]);

    public static int NormalizePageSize(int? requestedCount, PageSizeOptions options)
    {
        if (requestedCount is int count)
        {
            for (int optionIndex = 0; optionIndex < options.Supported.Length; optionIndex++)
            {
                if (options.Supported[optionIndex] == count)
                {
                    return count;
                }
            }
        }

        return options.Default;
    }
}
