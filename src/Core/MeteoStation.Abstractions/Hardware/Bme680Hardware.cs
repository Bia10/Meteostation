using System.Globalization;
using Iot.Device.Bmxx80;

namespace MeteoStation.Abstractions.Hardware;

public static class Bme680Hardware
{
    public const string CanonicalKind = "BME680";

    public const byte PrimaryI2cAddress = Bme680.DefaultI2cAddress;
    public const byte SecondaryI2cAddress = Bme680.SecondaryI2cAddress;

    // Bosch BME680 chip-id response and chip-id register address; the installed binding exposes the address names only.
    public const byte ExpectedChipId = 0x61;
    public const byte ChipIdRegisterAddress = 0xD0;

    public static ReadOnlySpan<byte> KnownI2cAddresses => [PrimaryI2cAddress, SecondaryI2cAddress];

    public static string SupportedAddressListLabel =>
        $"{FormatHexAddress(PrimaryI2cAddress)} or {FormatHexAddress(SecondaryI2cAddress)}";

    public static bool IsKnownAddress(byte address) => address is PrimaryI2cAddress or SecondaryI2cAddress;

    public static string FormatHexAddress(byte address) =>
        string.Create(CultureInfo.InvariantCulture, $"0x{address:X2}");

    public static string FormatRoleAddress(byte address) =>
        TryGetAddressRole(address, out string role)
            ? $"{role} ({FormatHexAddress(address)})"
            : $"I2C {FormatHexAddress(address)}";

    public static string FormatSensorLocation(byte address) =>
        TryGetAddressRole(address, out string role)
            ? $"{CanonicalKind} {role}"
            : $"{CanonicalKind} {FormatHexAddress(address)}";

    public static bool TryGetAddressRole(byte address, out string role)
    {
        role = address switch
        {
            PrimaryI2cAddress => "Primary",
            SecondaryI2cAddress => "Secondary",
            _ => string.Empty,
        };
        return role.Length > 0;
    }
}
