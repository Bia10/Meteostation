using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Hardware.Ft232h;
using MeteoStation.Hardware.Sensors;
using MeteoStation.Host;
using MeteoStation.Host.Endpoints;
using MeteoStation.Observability;
using MeteoStation.Pipeline;
using MeteoStation.Rules;
using MeteoStation.Storage.Jsonl;
using MeteoStation.Storage.Sqlite;
using Microsoft.Extensions.Logging;
using ZLogger;
using ZLogger.Providers;

using var bootstrapLoggerFactory = LoggerFactory.Create(logging =>
{
    logging.AddZLoggerConsole(options =>
    {
        options.UsePlainTextFormatter(formatter =>
        {
            formatter.SetPrefixFormatter(
                $"[{0:longdate}] [{1:short}] [{2}] ",
                (in MessageTemplate template, in LogInfo info) =>
                    template.Format(info.Timestamp, info.LogLevel, info.Category)
            );
        });
    });
    logging.AddZLoggerRollingFile(options =>
    {
        options.FilePathSelector = (timestamp, sequenceNumber) =>
            $"logs/meteostation_{timestamp.ToLocalTime():yyyy-MM-dd}_{sequenceNumber:000}.log";
        options.RollingInterval = RollingInterval.Day;
        options.RollingSizeKB = 10240; // 10MB
        options.UsePlainTextFormatter(formatter =>
        {
            formatter.SetPrefixFormatter(
                $"[{0:longdate}] [{1:short}] [{2}] ",
                (in MessageTemplate template, in LogInfo info) =>
                    template.Format(info.Timestamp, info.LogLevel, info.Category)
            );
        });
    });
});
var bootstrapLogger = bootstrapLoggerFactory.CreateLogger("Program");

try
{
    bootstrapLogger.ZLogInformation($"Starting MeteoStation host initialization...");

    var builder = WebApplication.CreateSlimBuilder(args);

    // Configure logging flow from start of app properly
    builder.Logging.ClearProviders();
    builder.Logging.AddZLoggerConsole(options =>
    {
        options.UsePlainTextFormatter(formatter =>
        {
            formatter.SetPrefixFormatter(
                $"[{0:longdate}] [{1:short}] [{2}] ",
                (in MessageTemplate template, in LogInfo info) =>
                    template.Format(info.Timestamp, info.LogLevel, info.Category)
            );
        });
    });
    builder.Logging.AddZLoggerRollingFile(options =>
    {
        options.FilePathSelector = (timestamp, sequenceNumber) =>
            $"logs/meteostation_{timestamp.ToLocalTime():yyyy-MM-dd}_{sequenceNumber:000}.log";
        options.RollingInterval = RollingInterval.Day;
        options.RollingSizeKB = 10240; // 10MB
        options.UsePlainTextFormatter(formatter =>
        {
            formatter.SetPrefixFormatter(
                $"[{0:longdate}] [{1:short}] [{2}] ",
                (in MessageTemplate template, in LogInfo info) =>
                    template.Format(info.Timestamp, info.LogLevel, info.Category)
            );
        });
    });

    builder.Services.AddMeteoStationConfiguration(builder.Configuration);
    builder.Services.AddMeteoStationHardware();
    builder.Services.AddMeteoStationSensors();
    builder.Services.AddMeteoStationPipeline();
    builder.Services.AddMeteoStationSqliteStorage();
    builder.Services.AddMeteoStationJsonlFallback();
    builder.Services.AddMeteoStationRules();
    builder.Services.AddMeteoStationAcquisition();
    builder.Services.AddMeteoStationObservability();

    builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.TypeInfoResolverChain.Insert(0, MeteoJsonContext.Default);
    });

    var app = builder.Build();

    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    logger.ZLogInformation($"MeteoStation configuration built successfully.");

    app.UseStaticFiles();
    app.MapDashboardEndpoints();
    app.MapAdapterEndpoints();
    app.MapStationEndpoints();
    app.MapHistoryEndpoints();
    app.MapAlertEndpoints();
    app.MapFailureEndpoints();
    app.MapStatusEndpoints();
    app.MapSettingsEndpoints();
    app.MapExportEndpoints();
    app.MapChartEndpoints();
    app.MapLiveEndpoints();
    app.MapHealthChecks("/health/live");
    app.MapHealthChecks("/health/ready");

    logger.ZLogInformation($"MeteoStation app is running...");
    app.Run();
}
catch (Exception ex)
{
    bootstrapLogger.ZLogCritical(ex, $"Critical error during application startup.");
    throw;
}
