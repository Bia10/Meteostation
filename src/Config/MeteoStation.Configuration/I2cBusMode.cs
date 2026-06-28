using System.Globalization;

namespace MeteoStation.Configuration;

public readonly record struct I2cBusMode(uint FrequencyKHz, string Name, string DisplayLabel, bool UseForRecovery);

public static class I2cBusModes
{
    public static readonly I2cBusMode Standard = new(100, "Standard-mode", "Standard-mode (up to 100 kHz)", true);
    public static readonly I2cBusMode Fast = new(400, "Fast-mode", "Fast-mode (up to 400 kHz)", true);
    public static readonly I2cBusMode FastPlus = new(1_000, "Fast-mode Plus", "Fast-mode Plus (up to 1000 kHz)", true);
    public static readonly I2cBusMode HighSpeed = new(
        3_400,
        "High-speed mode",
        "High-speed mode (up to 3400 kHz)",
        false
    );

    private static readonly I2cBusMode[] SupportedModes = [Standard, Fast, FastPlus, HighSpeed];
    private static readonly uint[] SupportedFrequencyValuesKHz =
    [
        Standard.FrequencyKHz,
        Fast.FrequencyKHz,
        FastPlus.FrequencyKHz,
        HighSpeed.FrequencyKHz,
    ];
    private static readonly uint[] RecoveryFrequencyValuesKHz =
    [
        FastPlus.FrequencyKHz,
        Fast.FrequencyKHz,
        Standard.FrequencyKHz,
    ];

    public static ReadOnlySpan<I2cBusMode> Supported => SupportedModes;
    public static IReadOnlyList<uint> SupportedFrequenciesKHz { get; } = Array.AsReadOnly(SupportedFrequencyValuesKHz);
    public static ReadOnlySpan<uint> RecoveryFrequenciesKHz => RecoveryFrequencyValuesKHz;

    public static string SupportedDisplayList =>
        string.Join(", ", SupportedModes[..^1].Select(static mode => mode.DisplayLabel))
        + $", or {SupportedModes[^1].DisplayLabel}";

    public static bool IsSupported(uint frequencyKHz) => TryFind(frequencyKHz, out _);

    public static string GetDisplayLabel(uint frequencyKHz) =>
        TryFind(frequencyKHz, out var mode)
            ? mode.DisplayLabel
            : $"Custom ({frequencyKHz.ToString(CultureInfo.InvariantCulture)} kHz)";

    public static bool TryFind(uint frequencyKHz, out I2cBusMode mode)
    {
        for (int modeIndex = 0; modeIndex < SupportedModes.Length; modeIndex++)
        {
            if (SupportedModes[modeIndex].FrequencyKHz == frequencyKHz)
            {
                mode = SupportedModes[modeIndex];
                return true;
            }
        }

        mode = default;
        return false;
    }
}
