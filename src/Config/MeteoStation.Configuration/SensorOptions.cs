using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Configuration;

public sealed class SensorOptions
{
    public string StationId { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public double? ElevationM { get; set; }
    public string Kind { get; set; } = Bme680Hardware.CanonicalKind;
    public string Address { get; set; } = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress);
}
