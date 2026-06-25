using System.Globalization;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/settings",
            async (
                MeteoStationOptions startupOptions,
                IMeteoStationSettings settings,
                AdapterFleetService fleet,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                await settings.InitializeAsync(ct);
                var editableSettings = CreateEditableSettings(settings.Current, startupOptions, fleet);
                context.Response.ContentType = "text/html; charset=utf-8";
                await Settings
                    .Create(
                        new SettingsView(
                            DateTimeOffset.UtcNow,
                            editableSettings,
                            editableSettings.Adapters,
                            I2cBusModes.SupportedFrequenciesKHz,
                            ReadNotice(context.Request.Query["status"]),
                            [],
                            ReadRestartedAdapters(context.Request.Query["restarted"])
                        )
                    )
                    .RenderAsync(context.Response.BodyWriter);
            }
        );

        endpoints.MapPost(
            "/settings",
            async (
                MeteoStationOptions startupOptions,
                IMeteoStationSettings settings,
                AdapterFleetService fleet,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                if (EndpointRequestGuard.RejectCrossSiteMutation(context))
                {
                    return;
                }

                await settings.InitializeAsync(ct);
                var previous = CreateEditableSettings(settings.Current, startupOptions, fleet);
                var form = await context.Request.ReadFormAsync(ct);
                string command = ReadString(form, "command");

                var errors = new List<string>();
                var next = string.Equals(command, "reset", StringComparison.OrdinalIgnoreCase)
                    ? MeteoStationRuntimeSettings.FromOptions(startupOptions)
                    : ReadSettings(form, previous, errors);

                if (errors.Count > 0)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    context.Response.ContentType = "text/html; charset=utf-8";
                    await Settings
                        .Create(
                            new SettingsView(
                                DateTimeOffset.UtcNow,
                                next,
                                next.Adapters,
                                I2cBusModes.SupportedFrequenciesKHz,
                                null,
                                [.. errors],
                                0
                            )
                        )
                        .RenderAsync(context.Response.BodyWriter);
                    return;
                }

                var previousReconnectOptions = previous.ApplyTo(startupOptions);
                var nextReconnectOptions = next.ApplyTo(startupOptions);

                await settings.ApplyAsync(next, ct);

                int restarted = 0;
                foreach (string serial in GetChangedAdapterSerials(previousReconnectOptions, nextReconnectOptions))
                {
                    if (fleet.RequestAdapterReconnect(serial))
                    {
                        restarted++;
                    }
                }

                string status = string.Equals(command, "reset", StringComparison.OrdinalIgnoreCase) ? "reset" : "saved";
                context.Response.Redirect(
                    $"/settings?status={status}&restarted={restarted.ToString(CultureInfo.InvariantCulture)}"
                );
            }
        );

        return endpoints;
    }

    private static MeteoStationRuntimeSettings CreateEditableSettings(
        MeteoStationRuntimeSettings current,
        MeteoStationOptions startupOptions,
        AdapterFleetService fleet
    )
    {
        var effectiveOptions = fleet.GetEffectiveOptions(current.ApplyTo(startupOptions));
        var editableSettings = current.Clone();
        editableSettings.Adapters = ToRuntimeAdapters(effectiveOptions.Adapters);
        return editableSettings;
    }

    private static RuntimeAdapterSettings[] ToRuntimeAdapters(AdapterOptions[] adapters)
    {
        if (adapters.Length == 0)
        {
            return [];
        }

        var runtimeAdapters = new RuntimeAdapterSettings[adapters.Length];
        for (int adapterIndex = 0; adapterIndex < adapters.Length; adapterIndex++)
        {
            var adapter = adapters[adapterIndex];
            runtimeAdapters[adapterIndex] = new RuntimeAdapterSettings
            {
                Name = adapter.Name,
                Serial = adapter.Serial,
                I2cFrequencyKHz = adapter.I2cFrequencyKHz,
                PeriodMs = adapter.PeriodMs,
            };
        }

        return runtimeAdapters;
    }

    private static MeteoStationRuntimeSettings ReadSettings(
        IFormCollection form,
        MeteoStationRuntimeSettings previous,
        List<string> errors
    )
    {
        var settings = new MeteoStationRuntimeSettings
        {
            Acquisition = new AcquisitionOptions
            {
                DefaultPeriodMs = ReadInt(
                    form,
                    "defaultPeriodMs",
                    MeteoStationOptionLimits.AcquisitionPeriodMs,
                    "Default period",
                    errors
                ),
                DefaultI2cFrequencyKHz = ReadI2cRate(form, "defaultI2cFrequencyKHz", "Default I2C bus mode", errors),
                WarmupSeconds = ReadInt(
                    form,
                    "warmupSeconds",
                    MeteoStationOptionLimits.WarmupSeconds,
                    "Warmup seconds",
                    errors
                ),
                AutoDiscoverHardware = previous.Acquisition.AutoDiscoverHardware,
                MaxConcurrentAdapters = ReadInt(
                    form,
                    "maxConcurrentAdapters",
                    MeteoStationOptionLimits.MaxConcurrentAdapters,
                    "Max concurrent adapters",
                    errors
                ),
                AdapterRetrySeconds = ReadInt(
                    form,
                    "adapterRetrySeconds",
                    MeteoStationOptionLimits.AdapterRetrySeconds,
                    "Adapter retry seconds",
                    errors
                ),
            },
            Rules = new RuleOptions
            {
                FrostWarningC = ReadDouble(
                    form,
                    "frostWarningC",
                    MeteoStationOptionLimits.FrostWarningC,
                    "Frost warning",
                    errors
                ),
                HighHumidityPercent = ReadDouble(
                    form,
                    "highHumidityPercent",
                    MeteoStationOptionLimits.HighHumidityPercent,
                    "High humidity",
                    errors
                ),
                PressureDropHPaPerHour = ReadDouble(
                    form,
                    "pressureDropHPaPerHour",
                    MeteoStationOptionLimits.PressureDropHPaPerHour,
                    "Pressure drop",
                    errors
                ),
                OfflineMultiplier = ReadInt(
                    form,
                    "offlineMultiplier",
                    MeteoStationOptionLimits.OfflineMultiplier,
                    "Offline multiplier",
                    errors
                ),
            },
            Ui = new UiOptions
            {
                StatusSnapshotSeconds = ReadInt(
                    form,
                    "statusSnapshotSeconds",
                    MeteoStationOptionLimits.LiveUiCadenceSeconds,
                    "Live status cadence",
                    errors
                ),
                ChartSnapshotSeconds = ReadInt(
                    form,
                    "chartSnapshotSeconds",
                    MeteoStationOptionLimits.LiveUiCadenceSeconds,
                    "Live chart cadence",
                    errors
                ),
                TextGlowEnabled = ReadBool(form, "textGlowEnabled"),
            },
            Adapters = new RuntimeAdapterSettings[previous.Adapters.Length],
        };

        for (int i = 0; i < previous.Adapters.Length; i++)
        {
            var adapter = previous.Adapters[i];
            settings.Adapters[i] = new RuntimeAdapterSettings
            {
                Name = adapter.Name,
                Serial = adapter.Serial,
                I2cFrequencyKHz = ReadOptionalI2cRate(form, $"adapter_{i}_i2cFrequencyKHz", adapter.Name, errors),
                PeriodMs = ReadOptionalInt(
                    form,
                    $"adapter_{i}_periodMs",
                    MeteoStationOptionLimits.AcquisitionPeriodMs,
                    adapter.Name,
                    errors
                ),
            };
        }

        return settings;
    }

    internal static IEnumerable<string> GetChangedAdapterSerials(MeteoStationOptions previous, MeteoStationOptions next)
    {
        bool restartAllAdapters = previous.Acquisition.WarmupSeconds != next.Acquisition.WarmupSeconds;
        Dictionary<string, AdapterOptions> nextBySerial = new(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in next.Adapters)
        {
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                nextBySerial[adapter.Serial] = adapter;
            }
        }

        foreach (var adapter in previous.Adapters)
        {
            if (string.IsNullOrWhiteSpace(adapter.Serial))
            {
                continue;
            }

            if (!nextBySerial.TryGetValue(adapter.Serial, out var updated))
            {
                yield return adapter.Serial;
                continue;
            }

            if (
                restartAllAdapters
                || adapter.I2cFrequencyKHz != updated.I2cFrequencyKHz
                || adapter.PeriodMs != updated.PeriodMs
            )
            {
                yield return adapter.Serial;
            }
        }
    }

    private static string? ReadNotice(string? status) =>
        status switch
        {
            "saved" => "Settings applied.",
            "reset" => "Startup defaults restored.",
            _ => null,
        };

    private static int ReadRestartedAdapters(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int restarted) ? restarted : 0;

    private static string ReadString(IFormCollection form, string key) =>
        Convert.ToString(form[key], CultureInfo.InvariantCulture);

    private static bool ReadBool(IFormCollection form, string key) => form.ContainsKey(key);

    private static int ReadInt(
        IFormCollection form,
        string key,
        IntOptionLimit limit,
        string label,
        List<string> errors
    )
    {
        string value = ReadString(form, key);
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
        {
            errors.Add($"{label} must be a whole number.");
            return limit.Min;
        }

        if (result < limit.Min || result > limit.Max)
        {
            errors.Add(
                $"{label} must be between {limit.Min.ToString(CultureInfo.InvariantCulture)} and {limit.Max.ToString(CultureInfo.InvariantCulture)}."
            );
        }

        return Math.Clamp(result, limit.Min, limit.Max);
    }

    private static int? ReadOptionalInt(
        IFormCollection form,
        string key,
        IntOptionLimit limit,
        string adapterName,
        List<string> errors
    )
    {
        string value = ReadString(form, key);
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
        {
            errors.Add($"{adapterName} period must be a whole number.");
            return null;
        }

        if (result < limit.Min || result > limit.Max)
        {
            errors.Add(
                $"{adapterName} period must be between {limit.Min.ToString(CultureInfo.InvariantCulture)} and {limit.Max.ToString(CultureInfo.InvariantCulture)} ms."
            );
        }

        return Math.Clamp(result, limit.Min, limit.Max);
    }

    private static double ReadDouble(
        IFormCollection form,
        string key,
        DoubleOptionLimit limit,
        string label,
        List<string> errors
    )
    {
        string value = ReadString(form, key);
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result))
        {
            errors.Add($"{label} must be a number.");
            return limit.Min;
        }

        if (result < limit.Min || result > limit.Max)
        {
            errors.Add(
                $"{label} must be between {limit.Min.ToString(CultureInfo.InvariantCulture)} and {limit.Max.ToString(CultureInfo.InvariantCulture)}."
            );
        }

        return Math.Clamp(result, limit.Min, limit.Max);
    }

    private static uint ReadI2cRate(IFormCollection form, string key, string label, List<string> errors)
    {
        string value = ReadString(form, key);
        if (!uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint result))
        {
            errors.Add($"{label} must be one of the supported bus modes.");
            return I2cBusModes.Standard.FrequencyKHz;
        }

        if (!I2cBusModes.IsSupported(result))
        {
            errors.Add($"{label} must be {I2cBusModes.SupportedDisplayList}.");
            return I2cBusModes.Standard.FrequencyKHz;
        }

        return result;
    }

    private static uint? ReadOptionalI2cRate(IFormCollection form, string key, string adapterName, List<string> errors)
    {
        string value = ReadString(form, key);
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint result))
        {
            errors.Add($"{adapterName} I2C bus mode must be one of the supported bus modes.");
            return null;
        }

        if (!I2cBusModes.IsSupported(result))
        {
            errors.Add($"{adapterName} I2C bus mode must be {I2cBusModes.SupportedDisplayList}.");
            return null;
        }

        return result;
    }
}
