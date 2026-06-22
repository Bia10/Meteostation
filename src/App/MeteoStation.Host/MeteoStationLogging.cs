using System;
using System.Globalization;
using MeteoStation.Configuration;
using Microsoft.Extensions.Logging;
using ZLogger;
using ZLogger.Providers;

namespace MeteoStation.Host;

internal static class MeteoStationLogging
{
    private const int RollingSizeKB = 10_240;

    public static ILoggingBuilder AddMeteoStationLogging(
        this ILoggingBuilder logging,
        MeteoStationPathContext? pathContext = null
    )
    {
        string resolvedDataRootPath = pathContext?.DataRootPath ?? Directory.GetCurrentDirectory();

        logging.AddZLoggerConsole(options =>
        {
            options.UsePlainTextFormatter(formatter =>
            {
                formatter.SetPrefixFormatter(
                    $"[{0:longdate}] [{1:short}] [{2}] ",
                    static (in MessageTemplate template, in LogInfo info) =>
                        template.Format(info.Timestamp, info.LogLevel, info.Category)
                );
            });
        });
        logging.AddZLoggerRollingFile(options =>
        {
            options.FilePathSelector = (timestamp, sequenceNumber) =>
                CreateRollingLogPath(resolvedDataRootPath, timestamp, sequenceNumber);
            options.RollingInterval = RollingInterval.Day;
            options.RollingSizeKB = RollingSizeKB;
            options.UsePlainTextFormatter(formatter =>
            {
                formatter.SetPrefixFormatter(
                    $"[{0:longdate}] [{1:short}] [{2}] ",
                    static (in MessageTemplate template, in LogInfo info) =>
                        template.Format(info.Timestamp, info.LogLevel, info.Category)
                );
            });
        });

        return logging;
    }

    private static string CreateRollingLogPath(string dataRootPath, DateTimeOffset timestamp, int sequenceNumber) =>
        MeteoStationPathResolver.ResolvePath(
            string.Create(
                CultureInfo.InvariantCulture,
                $"logs/meteostation_{timestamp.ToLocalTime():yyyy-MM-dd}_{sequenceNumber:000}.log"
            ),
            dataRootPath
        );
}
