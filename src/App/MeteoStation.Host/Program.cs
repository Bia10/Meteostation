using System;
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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZLogger;

string contentRootPath = MeteoStationPathResolver.ResolveContentRoot(AppContext.BaseDirectory, args);
string dataRootPath = MeteoStationPathResolver.ResolveDataRoot(args);
var pathContext = new MeteoStationPathContext(contentRootPath, dataRootPath);

using ILoggerFactory bootstrapLoggerFactory = LoggerFactory.Create(logging =>
    logging.AddMeteoStationLogging(pathContext)
);
var bootstrapLogger = bootstrapLoggerFactory.CreateLogger("Program");

try
{
    bootstrapLogger.ZLogInformation($"Starting MeteoStation host initialization...");

    var builder = WebApplication.CreateSlimBuilder(
        new WebApplicationOptions { Args = args, ContentRootPath = pathContext.ContentRootPath }
    );

    builder.Logging.ClearProviders();
    builder.Logging.AddMeteoStationLogging(pathContext);

    builder.Services.AddSingleton(pathContext);
    builder.Services.AddMeteoStationConfiguration(builder.Configuration);
    builder.Services.AddMeteoStationHardware();
    builder.Services.AddMeteoStationSensors();
    builder.Services.AddMeteoStationPipeline();
    builder.Services.AddMeteoStationSqliteStorage();
    builder.Services.AddMeteoStationJsonlFallback();
    builder.Services.AddMeteoStationRules();
    builder.Services.AddMeteoStationAcquisition();
    builder.Services.AddMeteoStationObservability();
    builder.Services.AddSingleton<LiveFrameStreamRenderer>();
    builder.Services.AddSingleton<EffectiveMeteoStationOptionsCache>();
    builder.Services.Configure<ForwardedHeadersOptions>(static options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    });
    builder.Services.AddHsts(static options =>
    {
        options.MaxAge = TimeSpan.FromDays(365);
        options.IncludeSubDomains = false;
    });

    builder.Services.ConfigureHttpJsonOptions(static options =>
    {
        options.SerializerOptions.TypeInfoResolverChain.Insert(0, MeteoJsonContext.Default);
    });

    var app = builder.Build();

    _ = app.Services.GetRequiredService<MeteoStationOptions>();

    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    logger.ZLogInformation($"MeteoStation configuration built successfully.");

    app.UseForwardedHeaders();
    app.UseMeteoStationManagementAccess();
    if (app.Environment.IsProduction())
    {
        app.UseHsts();
    }

    app.UseMeteoStationSecurityHeaders();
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
    app.MapHealthChecks("/health/live", MeteoHealthCheckEndpoints.CreateLivenessOptions());
    app.MapHealthChecks("/health/ready", MeteoHealthCheckEndpoints.CreateReadinessOptions());

    logger.ZLogInformation($"MeteoStation app is running...");
    app.Run();
}
catch (Exception ex)
{
    bootstrapLogger.ZLogCritical(ex, $"Critical error during application startup.");
    Environment.ExitCode = 1;
}
