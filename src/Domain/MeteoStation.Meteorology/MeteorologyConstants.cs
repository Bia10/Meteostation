namespace MeteoStation.Meteorology;

public static class MeteorologyConstants
{
    public const double KelvinOffsetCelsius = 273.15;
    public const double HumidexKelvinOffsetCelsius = 273.16;
    public const double HectoPascalsToPascals = 100.0;
    public const double PercentScale = 100.0;
    public const double GramsPerKilogram = 1_000.0;
    public const double MicroSiemensPerSiemens = 1_000_000.0;
    public const double SecondsPerHour = 3_600.0;
    public const double FahrenheitOffset = 32.0;
    public const double FahrenheitScale = 9.0 / 5.0;
    public const double CelsiusPerFahrenheitDegree = 5.0 / 9.0;

    public const double MagnusBaseVaporPressureHPa = 6.112;
    public const double MagnusLiquidCoefficientA = 17.62;
    public const double MagnusLiquidCoefficientB = 243.12;
    public const double MagnusIceCoefficientA = 22.46;
    public const double MagnusIceCoefficientB = 272.62;
    public const double HumidexBaseVaporPressureHPa = 6.11;
    public const double HumidexExponentFactorK = 5_417.753;

    public const double DryAirSpecificGasConstantJPerKgK = 287.05;
    public const double WaterVaporSpecificGasConstantJPerKgK = 461.5;
    public const double WaterVaporGasConstantRatio =
        DryAirSpecificGasConstantJPerKgK / WaterVaporSpecificGasConstantJPerKgK;
    public const double UniversalGasConstantJPerMolK = 8.314_462_618_153_24;
    public const double AvogadroConstantPerMol = 6.022_140_76e23;
    public const double DryAirMolarMassGPerMol = 28.965_46;
    public const double WaterVaporMolarMassGPerMol = 18.015_28;
    public const double DryAirOxygenMoleFraction = 0.2095;

    public const double DryAirSpecificHeatJPerKgK = 1_006.0;
    public const double WaterVaporSpecificHeatJPerKgK = 1_860.0;
    public const double LatentHeatOfVaporizationJPerKg = 2_501_000.0;

    public const double StandardSeaLevelPressureHPa = 1_013.25;
    public const double StandardSeaLevelPressurePa = StandardSeaLevelPressureHPa * HectoPascalsToPascals;
    public const double StandardSeaLevelTemperatureK = 288.15;
    public const double StandardSeaLevelDensityKgPerM3 = 1.225;
    public const double StandardTemperatureLapseRateKPerM = 0.0065;
    public const double StandardGravityMps2 = 9.80665;
    public const double StandardReferencePressureHPa = 1_000.0;
    public const double LiftedCondensationLevelMetersPerDegreeCelsius = 125.0;

    public const double IdealComfortHumidityPercent = 40.0;
    public const double ComfortTargetHumidityPercent = 45.0;
    public const double ComfortTargetTemperatureC = 22.0;
    public const double ComfortTemperatureLowerC = 20.0;
    public const double ComfortTemperatureUpperC = 26.0;
    public const double ComfortHumidityLowerPercent = 30.0;
    public const double ComfortHumidityUpperPercent = 60.0;
    public const double DewPointComfortDryThresholdC = 10.0;
    public const double DewPointComfortComfortableThresholdC = 16.0;
    public const double DewPointComfortHumidThresholdC = 20.0;
    public const double DewPointComfortMuggyThresholdC = 24.0;
    public const double HumidityScoreWeight = 0.25;
    public const double GasScoreWeight = 0.75;
    public const double DefaultGasBaselineOhms = 150_000.0;
    public const double IaqMaximumIndex = 500.0;
    public const double EstimatedEco2BaselinePpm = 400.0;
    public const double EstimatedEco2RangePpm = 1_600.0;
    public const double EstimatedEco2Exponent = 1.2;
    public const double EstimatedBvocBaselinePpm = 0.05;
    public const double EstimatedBvocRangePpm = 4.95;
    public const double EstimatedBvocExponent = 1.1;
    public const double StaticIaqSmoothingFactor = 0.2;
    public const double GasQualityCategoryExcellentMaximumIndex = 50.0;
    public const double GasQualityCategoryGoodMaximumIndex = 100.0;
    public const double GasQualityCategoryModerateMaximumIndex = 150.0;
    public const double GasQualityCategoryUnhealthyMaximumIndex = 200.0;
    public const int IaqAccuracyMinimumWarmupSamples = 10;
    public const int IaqAccuracyMinimumStableSamples = 30;
    public const double IaqAccuracyMinimumWarmupHours = 0.5;
    public const double IaqAccuracyMinimumStableHours = 3.0;
    public const double GasStabilizationTargetHours = 12.0;
    public const double OccupancyHumidityRiseThresholdGM3 = 0.6;
    public const double OccupancyTemperatureRiseThresholdC = 0.5;
    public const double OccupancyGasLoadThresholdPercent = 10.0;
    public const double CookingGasLoadThresholdPercent = 25.0;
    public const double CookingTemperatureRiseThresholdC = 0.7;
    public const double VentilationRecoveryThresholdPercent = 10.0;
    public const double MoldRiskRelativeHumidityOnsetPercent = 60.0;
    public const double MoldRiskRelativeHumidityFullScalePercent = 85.0;
    public const double MoldRiskDewPointDepressionThresholdC = 2.5;
    public const double HeatStressRiskOnsetC = 27.0;
    public const double HeatStressRiskFullScaleC = 40.0;
    public const double PressureTendencySteadyThresholdHPaPerHour = 0.2;
    public const double PressureTendencyStrongThresholdHPaPerHour = 1.5;
    public const double PressureAnomalyStrongThresholdHPa = 3.0;
    public const double RainNearbyHumidityRiseThresholdHPa = 0.5;
    public const double RainNearbyDewPointDepressionThresholdC = 2.5;
    public const double DoorWindowTemperatureStepThresholdC = 0.7;
    public const double DoorWindowHumidityStepThresholdPercent = 5.0;
    public const double HvacTemperatureOscillationThresholdC = 0.4;
    public const double HvacHumidityOscillationThresholdPercent = 2.0;
    public const int HvacMinimumOscillationSignChanges = 2;
    public const double ShowerHumidityRiseThresholdGM3 = 1.8;
    public const double ShowerDewPointRiseThresholdC = 1.5;
    public const double DehumidifierDewPointDropThresholdC = 1.0;
    public const double SensorEnclosureIssueRiskThresholdPercent = 60.0;
    public const double CondensationRiskMarginScaleC = 5.0;

    public const double PressureAltitudeScaleHeightM = 44_330.7692307692;
    public const double PressureAltitudeExponent = 0.1902632365084836;
    public const double PotentialTemperatureExponent = DryAirSpecificGasConstantJPerKgK / DryAirSpecificHeatJPerKgK;
    public const double DensityAltitudeExponent =
        1.0 / ((StandardGravityMps2 / (DryAirSpecificGasConstantJPerKgK * StandardTemperatureLapseRateKPerM)) - 1.0);

    public const double WetBulbArcTangentScale = 0.151977;
    public const double WetBulbSqrtHumidityOffset = 8.313659;
    public const double WetBulbHumidityShift = 1.676331;
    public const double WetBulbPowerScale = 0.00391838;
    public const double WetBulbPowerExponent = 1.5;
    public const double WetBulbHumidityArcTangentScale = 0.023101;
    public const double WetBulbOffsetCelsius = 4.686035;
    public const double WetBulbPotentialTemperatureMinimumC = -80.0;
    public const double WetBulbPotentialTemperatureMaximumC = 80.0;
    public const int WetBulbPotentialTemperatureSolverIterations = 40;

    public const double BoltonLclTemperatureOffsetK = 56.0;
    public const double BoltonLclTemperatureLogScale = 800.0;
    public const double BoltonEquivalentPotentialPressureExponent = 0.2854;
    public const double BoltonEquivalentPotentialPressureMoistureCorrection = 0.28;
    public const double BoltonEquivalentPotentialTemperatureFactorK = 3_376.0;
    public const double BoltonEquivalentPotentialTemperatureOffset = 2.54;
    public const double BoltonEquivalentPotentialTemperatureMixingCorrection = 0.81;

    public const double HumidexCoefficient = 0.5555;
    public const double HumidexBaseline = 10.0;
    public const double ApparentTemperatureVaporPressureWeight = 0.33;
    public const double ApparentTemperatureCalmWindOffsetCelsius = 4.0;

    public const double HeatIndexSimpleBaseline = 61.0;
    public const double HeatIndexSimpleTemperatureOffsetF = 68.0;
    public const double HeatIndexSimpleTemperatureScale = 1.2;
    public const double HeatIndexSimpleHumidityScale = 0.094;
    public const double HeatIndexFullRegressionMinimumF = 80.0;
    public const double HeatIndexLowHumidityThresholdPercent = 13.0;
    public const double HeatIndexHighHumidityThresholdPercent = 85.0;
    public const double HeatIndexLowHumidityMaximumF = 112.0;
    public const double HeatIndexHighHumidityMaximumF = 87.0;
    public const double HeatIndexAdjustmentLowTemperaturePivotF = 95.0;
    public const double HeatIndexAdjustmentLowTemperatureRangeF = 17.0;
    public const double HeatIndexAdjustmentHighTemperaturePivotF = 87.0;
    public const double HeatIndexRothfuszCoefficient0 = -42.379;
    public const double HeatIndexRothfuszCoefficient1 = 2.049_015_23;
    public const double HeatIndexRothfuszCoefficient2 = 10.143_331_27;
    public const double HeatIndexRothfuszCoefficient3 = -0.224_755_41;
    public const double HeatIndexRothfuszCoefficient4 = -0.006_837_83;
    public const double HeatIndexRothfuszCoefficient5 = -0.054_817_17;
    public const double HeatIndexRothfuszCoefficient6 = 0.001_228_74;
    public const double HeatIndexRothfuszCoefficient7 = 0.000_852_82;
    public const double HeatIndexRothfuszCoefficient8 = -0.000_001_99;

    public const double SutherlandReferenceTemperatureK = 273.15;
    public const double SutherlandReferenceDynamicViscosityPaS = 1.716e-5;
    public const double SutherlandConstantK = 111.0;
    public const double ThermalConductivityReferenceWPerMK = 0.0241;
    public const double ThermalConductivityReferenceTemperatureK = 273.15;
    public const double ThermalConductivityTemperatureExponent = 0.9;
    public const double RadioRefractivityDryAirCoefficient = 77.6;
    public const double RadioRefractivityWaterVaporCoefficient = 3.73e5;
    public const double RefractivityToRefractiveIndexScale = 1.0e-6;
    public const double TimeSeriesChangePointSigmaThreshold = 2.0;
    public const double DecorrelationAutocorrelationThreshold = 0.36787944117144233;
    public const int CrossCorrelationMaximumLagSteps = 12;
    public const double DiurnalCyclePeriodHours = 24.0;

    public const double HumidityRiseEventThresholdGM3 = 1.5;
    public const double DryingEventThresholdGM3 = 1.5;
    public const double GasLoadDropRatioThreshold = 0.8;
    public const double VentilationGasRecoveryRatioThreshold = 1.2;
    public const double VentilationHumidityDropThresholdGM3 = 0.5;
    public const double RapidPressureChangeThresholdHPaPerHour = 1.5;
    public const double RelativeAltitudeChangeThresholdM = 3.0;
    public static readonly TimeSpan ShortEventWindow = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan LongEventWindow = TimeSpan.FromHours(3);
}
