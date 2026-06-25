namespace MeteoStation.Meteorology;

public readonly record struct MeteorologyState
{
    public double? RelativeHumidityRatio { get; init; }
    public double? DewPointC { get; init; }
    public double? FrostPointC { get; init; }
    public double? WetBulbTemperatureC { get; init; }
    public double? DewPointDepressionC { get; init; }
    public double? SaturationVaporPressureHPa { get; init; }
    public double? SaturationVaporPressureOverIceHPa { get; init; }
    public double? ActualVaporPressureHPa { get; init; }
    public double? VaporPressureDeficitHPa { get; init; }
    public double? AbsoluteHumidityGM3 { get; init; }
    public double? MixingRatioGKg { get; init; }
    public double? SaturationMixingRatioGKg { get; init; }
    public double? SpecificHumidityGKg { get; init; }
    public double? DryAirPartialPressureHPa { get; init; }
    public double? DryAirDensityKgM3 { get; init; }
    public double? MoistAirDensityKgM3 { get; init; }
    public double? VirtualTemperatureC { get; init; }
    public double? PotentialTemperatureK { get; init; }
    public double? VirtualPotentialTemperatureK { get; init; }
    public double? EquivalentPotentialTemperatureK { get; init; }
    public double? WetBulbPotentialTemperatureK { get; init; }
    public double? SpecificEnthalpyKJKg { get; init; }
    public double? SensibleEnthalpyKJKg { get; init; }
    public double? LatentEnthalpyKJKg { get; init; }
    public double? SensibleHeatFraction { get; init; }
    public double? LatentHeatFraction { get; init; }
    public double? MoistAirSpecificHeatJPerKgK { get; init; }
    public double? MoistAirSpecificGasConstantJPerKgK { get; init; }
    public double? HeatCapacityRatio { get; init; }
    public double? SpeedOfSoundMps { get; init; }
    public double? DynamicViscosityPaS { get; init; }
    public double? KinematicViscosityM2S { get; init; }
    public double? ThermalConductivityWPerMK { get; init; }
    public double? ThermalDiffusivityM2S { get; init; }
    public double? PrandtlNumber { get; init; }
    public double? TotalMolarDensityMolM3 { get; init; }
    public double? WaterVaporMolarDensityMolM3 { get; init; }
    public double? WaterVaporMoleculesPerM3 { get; init; }
    public double? DryAirMoleFraction { get; init; }
    public double? WaterVaporMoleFraction { get; init; }
    public double? MeanMolarMassGPerMol { get; init; }
    public double? OxygenPartialPressureHPa { get; init; }
    public double? LiftedCondensationLevelM { get; init; }
    public double? PressureAltitudeM { get; init; }
    public double? DensityAltitudeM { get; init; }
    public double? RelativeAirDensityPercent { get; init; }
    public double? RadioRefractivityN { get; init; }
    public double? RefractiveIndex { get; init; }
    public double? HeatIndexC { get; init; }
    public double? HumidexC { get; init; }
    public double? ApparentTemperatureC { get; init; }
    public double? CloudBaseEstimateM { get; init; }
    public double? HumidifierControlErrorPercent { get; init; }
    public double? DehumidifierControlErrorPercent { get; init; }
    public double? CondensationRiskPercent { get; init; }
    public string? DewPointComfortClass { get; init; }
    public string? IndoorComfortZone { get; init; }
    public string? AirQualityCategory { get; init; }
    public double? GasScorePercent { get; init; }
    public double? EstimatedIaqIndex { get; init; }
    public double? HumidityCompensatedGasScorePercent { get; init; }
    public double? GasLoadPercent { get; init; }
    public double? EstimatedEco2Ppm { get; init; }
    public double? EstimatedBvocPpm { get; init; }
    public double? GasConductanceMicroSiemens { get; init; }
    public double? GasBaselineRatio { get; init; }
    public double? Log10GasResistance { get; init; }
    public double? GasBaselineLog10Delta { get; init; }
    public double? BoilingPointC { get; init; }

    public bool HasMoistAirState => DewPointC is not null;
    public bool HasPressureState => PressureAltitudeM is not null;
    public bool HasGasState => GasConductanceMicroSiemens is not null;
}
