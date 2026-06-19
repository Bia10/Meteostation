namespace MeteoStation.Meterology;

public static class MeterologyCalculator
{
    public static MeterologyState Calculate(
        in MeterologyInput input,
        double gasBaselineOhms = MeterologyConstants.DefaultGasBaselineOhms
    )
    {
        var state = new MeterologyState();

        if (
            input.TemperatureC is double temperatureC
            && input.RelativeHumidityPercent is double relativeHumidityPercent
        )
        {
            state = CalculateThermodynamicState(in input, state, temperatureC, relativeHumidityPercent);
        }
        else if (input.PressureHPa is double pressureHPa && pressureHPa > 0.0)
        {
            state = state with
            {
                PressureAltitudeM = CalculatePressureAltitudeM(pressureHPa),
                BoilingPointC = CalculateBoilingPointC(pressureHPa),
            };
        }

        return CalculateGasState(in input, state, gasBaselineOhms);
    }

    private static MeterologyState CalculateThermodynamicState(
        in MeterologyInput input,
        MeterologyState state,
        double temperatureC,
        double relativeHumidityPercent
    )
    {
        double temperatureKelvin = temperatureC + MeterologyConstants.KelvinOffsetCelsius;
        if (temperatureKelvin <= 0.0)
        {
            return state;
        }

        double clampedRelativeHumidityPercent = Math.Clamp(
            relativeHumidityPercent,
            0.0,
            MeterologyConstants.PercentScale
        );
        double relativeHumidityRatio = clampedRelativeHumidityPercent / MeterologyConstants.PercentScale;
        double saturationVaporPressureHPa = CalculateSaturationVaporPressureOverLiquidHPa(temperatureC);
        double? saturationVaporPressureOverIceHPa =
            temperatureC <= 0.0 ? CalculateSaturationVaporPressureOverIceHPa(temperatureC) : null;
        double actualVaporPressureHPa = saturationVaporPressureHPa * relativeHumidityRatio;
        double? dewPointC = CalculateDewPointC(actualVaporPressureHPa);
        double? frostPointC = CalculateFrostPointC(actualVaporPressureHPa);
        double? wetBulbTemperatureC = CalculateWetBulbTemperatureC(temperatureC, clampedRelativeHumidityPercent);
        double vaporPressureDeficitHPa = saturationVaporPressureHPa - actualVaporPressureHPa;
        double absoluteHumidityGM3 = CalculateAbsoluteHumidityGM3(actualVaporPressureHPa, temperatureKelvin);
        double? humidexC = dewPointC is null ? null : CalculateHumidexC(temperatureC, dewPointC.Value);
        double? heatIndexC = CalculateHeatIndexC(temperatureC, clampedRelativeHumidityPercent);
        double apparentTemperatureC = CalculateApparentTemperatureC(temperatureC, actualVaporPressureHPa);
        double? cloudBaseEstimateM = dewPointC is null
            ? null
            : CalculateApproximateCloudBaseM(temperatureC, dewPointC.Value);
        double humidifierControlErrorPercent = CalculateHumidifierControlErrorPercent(clampedRelativeHumidityPercent);
        double dehumidifierControlErrorPercent = CalculateDehumidifierControlErrorPercent(
            clampedRelativeHumidityPercent
        );
        double? condensationRiskPercent = dewPointC is null
            ? null
            : CalculateCondensationRiskPercent(temperatureC, dewPointC.Value);

        state = state with
        {
            RelativeHumidityRatio = relativeHumidityRatio,
            DewPointC = dewPointC,
            FrostPointC = frostPointC,
            WetBulbTemperatureC = wetBulbTemperatureC,
            DewPointDepressionC = dewPointC is null ? null : temperatureC - dewPointC.Value,
            SaturationVaporPressureHPa = saturationVaporPressureHPa,
            SaturationVaporPressureOverIceHPa = saturationVaporPressureOverIceHPa,
            ActualVaporPressureHPa = actualVaporPressureHPa,
            VaporPressureDeficitHPa = vaporPressureDeficitHPa,
            AbsoluteHumidityGM3 = absoluteHumidityGM3,
            HeatIndexC = heatIndexC,
            HumidexC = humidexC,
            ApparentTemperatureC = apparentTemperatureC,
            CloudBaseEstimateM = cloudBaseEstimateM,
            HumidifierControlErrorPercent = humidifierControlErrorPercent,
            DehumidifierControlErrorPercent = dehumidifierControlErrorPercent,
            CondensationRiskPercent = condensationRiskPercent,
            DewPointComfortClass = dewPointC is null ? null : ClassifyDewPointComfort(dewPointC.Value),
            IndoorComfortZone = ClassifyIndoorComfortZone(temperatureC, clampedRelativeHumidityPercent),
            BoilingPointC = CalculateBoilingPointC(input.PressureHPa),
        };

        return input.PressureHPa is double pressureHPa && pressureHPa > actualVaporPressureHPa
            ? CalculateMoistAirPressureState(
                state,
                temperatureC,
                temperatureKelvin,
                saturationVaporPressureHPa,
                actualVaporPressureHPa,
                dewPointC,
                pressureHPa
            )
            : state;
    }

    private static MeterologyState CalculateMoistAirPressureState(
        MeterologyState state,
        double temperatureC,
        double temperatureKelvin,
        double saturationVaporPressureHPa,
        double actualVaporPressureHPa,
        double? dewPointC,
        double pressureHPa
    )
    {
        double dryAirPartialPressureHPa = pressureHPa - actualVaporPressureHPa;
        double actualPressurePa = pressureHPa * MeterologyConstants.HectoPascalsToPascals;
        double dryAirPartialPressurePa = dryAirPartialPressureHPa * MeterologyConstants.HectoPascalsToPascals;
        double actualVaporPressurePa = actualVaporPressureHPa * MeterologyConstants.HectoPascalsToPascals;
        double mixingRatioKgKg = CalculateMixingRatioKgKg(actualVaporPressureHPa, pressureHPa);
        double specificHumidityKgKg = mixingRatioKgKg / (1.0 + mixingRatioKgKg);
        double saturationMixingRatioKgKg = CalculateMixingRatioKgKg(saturationVaporPressureHPa, pressureHPa);
        double virtualTemperatureKelvin = CalculateVirtualTemperatureKelvin(temperatureKelvin, mixingRatioKgKg);
        double dryAirDensityKgM3 =
            dryAirPartialPressurePa / (MeterologyConstants.DryAirSpecificGasConstantJPerKgK * temperatureKelvin);
        double moistAirDensityKgM3 =
            actualPressurePa / (MeterologyConstants.DryAirSpecificGasConstantJPerKgK * virtualTemperatureKelvin);
        double potentialTemperatureK =
            temperatureKelvin
            * Math.Pow(
                MeterologyConstants.StandardReferencePressureHPa / pressureHPa,
                MeterologyConstants.PotentialTemperatureExponent
            );
        double virtualPotentialTemperatureK =
            virtualTemperatureKelvin
            * Math.Pow(
                MeterologyConstants.StandardReferencePressureHPa / pressureHPa,
                MeterologyConstants.PotentialTemperatureExponent
            );
        double equivalentPotentialTemperatureK = dewPointC is null
            ? potentialTemperatureK
            : CalculateEquivalentPotentialTemperatureKelvin(
                temperatureKelvin,
                pressureHPa,
                dewPointC.Value + MeterologyConstants.KelvinOffsetCelsius,
                mixingRatioKgKg
            );
        double? wetBulbPotentialTemperatureK = CalculateWetBulbPotentialTemperatureFromEquivalentPotentialTemperatureK(
            equivalentPotentialTemperatureK
        );
        double latentEnthalpyKJKg =
            (mixingRatioKgKg * MeterologyConstants.LatentHeatOfVaporizationJPerKg)
            / MeterologyConstants.GramsPerKilogram;
        double sensibleEnthalpyKJKg =
            (
                MeterologyConstants.DryAirSpecificHeatJPerKgK * temperatureC
                + mixingRatioKgKg * (MeterologyConstants.WaterVaporSpecificHeatJPerKgK * temperatureC)
            ) / MeterologyConstants.GramsPerKilogram;
        double specificEnthalpyKJKg = sensibleEnthalpyKJKg + latentEnthalpyKJKg;
        double moistAirSpecificHeatJPerKgK =
            ((1.0 - specificHumidityKgKg) * MeterologyConstants.DryAirSpecificHeatJPerKgK)
            + (specificHumidityKgKg * MeterologyConstants.WaterVaporSpecificHeatJPerKgK);
        double moistAirSpecificGasConstantJPerKgK = actualPressurePa / (moistAirDensityKgM3 * temperatureKelvin);
        double moistAirIsochoricSpecificHeatJPerKgK = moistAirSpecificHeatJPerKgK - moistAirSpecificGasConstantJPerKgK;
        double? heatCapacityRatio =
            moistAirIsochoricSpecificHeatJPerKgK <= 0.0
                ? null
                : moistAirSpecificHeatJPerKgK / moistAirIsochoricSpecificHeatJPerKgK;
        double? speedOfSoundMps = heatCapacityRatio is null
            ? null
            : Math.Sqrt(heatCapacityRatio.Value * moistAirSpecificGasConstantJPerKgK * temperatureKelvin);
        double dynamicViscosityPaS = CalculateDynamicViscosityForKelvinPaS(temperatureKelvin);
        double kinematicViscosityM2S = dynamicViscosityPaS / moistAirDensityKgM3;
        double thermalConductivityWPerMK = CalculateThermalConductivityForKelvinWPerMK(temperatureKelvin);
        double thermalDiffusivityM2S = thermalConductivityWPerMK / (moistAirDensityKgM3 * moistAirSpecificHeatJPerKgK);
        double prandtlNumber = (dynamicViscosityPaS * moistAirSpecificHeatJPerKgK) / thermalConductivityWPerMK;
        double totalMolarDensityMolM3 =
            actualPressurePa / (MeterologyConstants.UniversalGasConstantJPerMolK * temperatureKelvin);
        double waterVaporMolarDensityMolM3 =
            actualVaporPressurePa / (MeterologyConstants.UniversalGasConstantJPerMolK * temperatureKelvin);
        double waterVaporMoleFraction = actualVaporPressureHPa / pressureHPa;
        double dryAirMoleFraction = 1.0 - waterVaporMoleFraction;
        double waterVaporMoleculesPerM3 = waterVaporMolarDensityMolM3 * MeterologyConstants.AvogadroConstantPerMol;
        double meanMolarMassGPerMol =
            (dryAirMoleFraction * MeterologyConstants.DryAirMolarMassGPerMol)
            + (waterVaporMoleFraction * MeterologyConstants.WaterVaporMolarMassGPerMol);
        double pressureAltitudeM = CalculatePressureAltitudeM(pressureHPa);
        double densityAltitudeM = CalculateDensityAltitudeM(moistAirDensityKgM3);
        double relativeAirDensityPercent =
            (moistAirDensityKgM3 / MeterologyConstants.StandardSeaLevelDensityKgPerM3)
            * MeterologyConstants.PercentScale;
        double radioRefractivityN = CalculateRadioRefractivityForKelvinN(
            pressureHPa,
            actualVaporPressureHPa,
            temperatureKelvin
        );

        return state with
        {
            MixingRatioGKg = mixingRatioKgKg * MeterologyConstants.GramsPerKilogram,
            SaturationMixingRatioGKg = saturationMixingRatioKgKg * MeterologyConstants.GramsPerKilogram,
            SpecificHumidityGKg = specificHumidityKgKg * MeterologyConstants.GramsPerKilogram,
            DryAirPartialPressureHPa = dryAirPartialPressureHPa,
            DryAirDensityKgM3 = dryAirDensityKgM3,
            MoistAirDensityKgM3 = moistAirDensityKgM3,
            VirtualTemperatureC = virtualTemperatureKelvin - MeterologyConstants.KelvinOffsetCelsius,
            PotentialTemperatureK = potentialTemperatureK,
            VirtualPotentialTemperatureK = virtualPotentialTemperatureK,
            EquivalentPotentialTemperatureK = equivalentPotentialTemperatureK,
            WetBulbPotentialTemperatureK = wetBulbPotentialTemperatureK,
            SpecificEnthalpyKJKg = specificEnthalpyKJKg,
            SensibleEnthalpyKJKg = sensibleEnthalpyKJKg,
            LatentEnthalpyKJKg = latentEnthalpyKJKg,
            SensibleHeatFraction = specificEnthalpyKJKg == 0.0 ? null : sensibleEnthalpyKJKg / specificEnthalpyKJKg,
            LatentHeatFraction = specificEnthalpyKJKg == 0.0 ? null : latentEnthalpyKJKg / specificEnthalpyKJKg,
            MoistAirSpecificHeatJPerKgK = moistAirSpecificHeatJPerKgK,
            MoistAirSpecificGasConstantJPerKgK = moistAirSpecificGasConstantJPerKgK,
            HeatCapacityRatio = heatCapacityRatio,
            SpeedOfSoundMps = speedOfSoundMps,
            DynamicViscosityPaS = dynamicViscosityPaS,
            KinematicViscosityM2S = kinematicViscosityM2S,
            ThermalConductivityWPerMK = thermalConductivityWPerMK,
            ThermalDiffusivityM2S = thermalDiffusivityM2S,
            PrandtlNumber = prandtlNumber,
            TotalMolarDensityMolM3 = totalMolarDensityMolM3,
            WaterVaporMolarDensityMolM3 = waterVaporMolarDensityMolM3,
            WaterVaporMoleculesPerM3 = waterVaporMoleculesPerM3,
            DryAirMoleFraction = dryAirMoleFraction,
            WaterVaporMoleFraction = waterVaporMoleFraction,
            MeanMolarMassGPerMol = meanMolarMassGPerMol,
            OxygenPartialPressureHPa = MeterologyConstants.DryAirOxygenMoleFraction * dryAirPartialPressureHPa,
            LiftedCondensationLevelM = dewPointC is null
                ? null
                : Math.Max(
                    0.0,
                    MeterologyConstants.LiftedCondensationLevelMetersPerDegreeCelsius * (temperatureC - dewPointC.Value)
                ),
            PressureAltitudeM = pressureAltitudeM,
            DensityAltitudeM = densityAltitudeM,
            RelativeAirDensityPercent = relativeAirDensityPercent,
            RadioRefractivityN = radioRefractivityN,
            RefractiveIndex = 1.0 + (radioRefractivityN * MeterologyConstants.RefractivityToRefractiveIndexScale),
        };
    }

    private static MeterologyState CalculateGasState(
        in MeterologyInput input,
        MeterologyState state,
        double gasBaselineOhms
    )
    {
        if (input.GasResistanceOhms is not double gasResistanceOhms || gasResistanceOhms <= 0.0)
        {
            return state;
        }

        double gasConductanceMicroSiemens = MeterologyConstants.MicroSiemensPerSiemens / gasResistanceOhms;
        double log10GasResistance = Math.Log10(gasResistanceOhms);

        state = state with
        {
            GasConductanceMicroSiemens = gasConductanceMicroSiemens,
            Log10GasResistance = log10GasResistance,
        };

        if (gasBaselineOhms <= 0.0)
        {
            return state;
        }

        double gasBaselineRatio = gasResistanceOhms / gasBaselineOhms;
        double gasBaselineLog10Delta = log10GasResistance - Math.Log10(gasBaselineOhms);
        double humidityCompensatedGasScorePercent =
            Math.Clamp(gasBaselineRatio, 0.0, 1.0) * MeterologyConstants.PercentScale;
        double gasLoadPercent = Math.Clamp(1.0 - gasBaselineRatio, 0.0, 1.0) * MeterologyConstants.PercentScale;
        double directGasScorePercent = humidityCompensatedGasScorePercent;

        state = state with
        {
            GasBaselineRatio = gasBaselineRatio,
            GasBaselineLog10Delta = gasBaselineLog10Delta,
            HumidityCompensatedGasScorePercent = humidityCompensatedGasScorePercent,
            GasLoadPercent = gasLoadPercent,
        };

        if (input.RelativeHumidityPercent is double gasRelativeHumidityPercent)
        {
            double gasScorePercent = CalculateGasScorePercent(
                gasResistanceOhms,
                gasRelativeHumidityPercent,
                gasBaselineOhms
            );
            directGasScorePercent = gasScorePercent;

            state = state with { GasScorePercent = gasScorePercent };
        }

        double estimatedIaqIndex = CalculateEstimatedIaqIndex(directGasScorePercent);
        double estimatedEco2Ppm = CalculateEstimatedEco2Ppm(estimatedIaqIndex);
        double estimatedBvocPpm = CalculateEstimatedBvocPpm(estimatedIaqIndex);

        return state with
        {
            EstimatedIaqIndex = estimatedIaqIndex,
            EstimatedEco2Ppm = estimatedEco2Ppm,
            EstimatedBvocPpm = estimatedBvocPpm,
            AirQualityCategory = ClassifyAirQualityCategory(estimatedIaqIndex),
        };
    }

    public static double CalculateRelativeHumidityAtTemperaturePercent(
        double actualVaporPressureHPa,
        double targetTemperatureC
    )
    {
        double targetSaturationVaporPressureHPa = CalculateSaturationVaporPressureOverLiquidHPa(targetTemperatureC);
        if (targetSaturationVaporPressureHPa <= 0.0)
        {
            return 0.0;
        }

        return Math.Clamp(
            (actualVaporPressureHPa / targetSaturationVaporPressureHPa) * MeterologyConstants.PercentScale,
            0.0,
            MeterologyConstants.PercentScale
        );
    }

    public static double CalculateSeaLevelPressureHPa(
        double stationPressureHPa,
        double elevationM,
        double meanVirtualTemperatureC
    )
    {
        double meanVirtualTemperatureK = meanVirtualTemperatureC + MeterologyConstants.KelvinOffsetCelsius;
        return stationPressureHPa
            * Math.Exp(
                (MeterologyConstants.StandardGravityMps2 * elevationM)
                    / (MeterologyConstants.DryAirSpecificGasConstantJPerKgK * meanVirtualTemperatureK)
            );
    }

    public static double CalculateRelativeVerticalDisplacementM(
        double initialPressureHPa,
        double currentPressureHPa,
        double meanVirtualTemperatureC
    )
    {
        double meanVirtualTemperatureK = meanVirtualTemperatureC + MeterologyConstants.KelvinOffsetCelsius;
        return (MeterologyConstants.DryAirSpecificGasConstantJPerKgK * meanVirtualTemperatureK)
            / MeterologyConstants.StandardGravityMps2
            * Math.Log(initialPressureHPa / currentPressureHPa);
    }

    public static double CalculateVerticalSpeedMps(
        double pressureTrendHPaPerHour,
        double pressureHPa,
        double virtualTemperatureC
    )
    {
        double pressureTrendHPaPerSecond = pressureTrendHPaPerHour / MeterologyConstants.SecondsPerHour;
        double virtualTemperatureK = virtualTemperatureC + MeterologyConstants.KelvinOffsetCelsius;
        return -(MeterologyConstants.DryAirSpecificGasConstantJPerKgK * virtualTemperatureK)
            / (MeterologyConstants.StandardGravityMps2 * pressureHPa)
            * pressureTrendHPaPerSecond;
    }

    public static double CalculateMoistStaticEnergyKJKg(double temperatureC, double specificHumidityGKg, double heightM)
    {
        double temperatureK = temperatureC + MeterologyConstants.KelvinOffsetCelsius;
        double specificHumidityKgKg = specificHumidityGKg / MeterologyConstants.GramsPerKilogram;
        double moistStaticEnergyJPerKg =
            (MeterologyConstants.DryAirSpecificHeatJPerKgK * temperatureK)
            + (MeterologyConstants.StandardGravityMps2 * heightM)
            + (MeterologyConstants.LatentHeatOfVaporizationJPerKg * specificHumidityKgKg);

        return moistStaticEnergyJPerKg / MeterologyConstants.GramsPerKilogram;
    }

    public static double CalculateEquivalentPotentialTemperatureK(
        double temperatureC,
        double pressureHPa,
        double dewPointC,
        double mixingRatioGKg
    )
    {
        double temperatureKelvin = temperatureC + MeterologyConstants.KelvinOffsetCelsius;
        double dewPointKelvin = dewPointC + MeterologyConstants.KelvinOffsetCelsius;
        double mixingRatioKgKg = mixingRatioGKg / MeterologyConstants.GramsPerKilogram;

        return CalculateEquivalentPotentialTemperatureKelvin(
            temperatureKelvin,
            pressureHPa,
            dewPointKelvin,
            mixingRatioKgKg
        );
    }

    public static double? CalculateWetBulbPotentialTemperatureK(double equivalentPotentialTemperatureK) =>
        CalculateWetBulbPotentialTemperatureFromEquivalentPotentialTemperatureK(equivalentPotentialTemperatureK);

    public static double CalculateApparentTemperatureC(double temperatureC, double actualVaporPressureHPa) =>
        temperatureC
        + (
            MeterologyConstants.ApparentTemperatureVaporPressureWeight * actualVaporPressureHPa
            - MeterologyConstants.ApparentTemperatureCalmWindOffsetCelsius
        );

    public static double CalculateDynamicViscosityPaS(double temperatureC) =>
        CalculateDynamicViscosityForKelvinPaS(temperatureC + MeterologyConstants.KelvinOffsetCelsius);

    public static double CalculateThermalConductivityWPerMK(double temperatureC) =>
        CalculateThermalConductivityForKelvinWPerMK(temperatureC + MeterologyConstants.KelvinOffsetCelsius);

    public static double CalculateRadioRefractivityN(
        double pressureHPa,
        double actualVaporPressureHPa,
        double temperatureC
    ) =>
        CalculateRadioRefractivityForKelvinN(
            pressureHPa,
            actualVaporPressureHPa,
            temperatureC + MeterologyConstants.KelvinOffsetCelsius
        );

    public static double CalculateStaticPressureForceN(double pressureHPa, double areaM2) =>
        pressureHPa * MeterologyConstants.HectoPascalsToPascals * areaM2;

    public static double CalculateBuoyantForceN(double fluidDensityKgM3, double displacedVolumeM3) =>
        fluidDensityKgM3 * MeterologyConstants.StandardGravityMps2 * displacedVolumeM3;

    public static double CalculateReynoldsNumber(
        double fluidDensityKgM3,
        double flowSpeedMps,
        double characteristicLengthM,
        double dynamicViscosityPaS
    ) => (fluidDensityKgM3 * flowSpeedMps * characteristicLengthM) / dynamicViscosityPaS;

    public static double CalculateEstimatedIaqIndex(double gasQualityScorePercent) =>
        Math.Clamp(
            (MeterologyConstants.PercentScale - gasQualityScorePercent)
                * (MeterologyConstants.IaqMaximumIndex / MeterologyConstants.PercentScale),
            0.0,
            MeterologyConstants.IaqMaximumIndex
        );

    public static double CalculateEstimatedEco2Ppm(double estimatedIaqIndex)
    {
        double normalizedIaqIndex = Math.Clamp(estimatedIaqIndex / MeterologyConstants.IaqMaximumIndex, 0.0, 1.0);

        return MeterologyConstants.EstimatedEco2BaselinePpm
            + (
                Math.Pow(normalizedIaqIndex, MeterologyConstants.EstimatedEco2Exponent)
                * MeterologyConstants.EstimatedEco2RangePpm
            );
    }

    public static double CalculateEstimatedBvocPpm(double estimatedIaqIndex)
    {
        double normalizedIaqIndex = Math.Clamp(estimatedIaqIndex / MeterologyConstants.IaqMaximumIndex, 0.0, 1.0);

        return MeterologyConstants.EstimatedBvocBaselinePpm
            + (
                Math.Pow(normalizedIaqIndex, MeterologyConstants.EstimatedBvocExponent)
                * MeterologyConstants.EstimatedBvocRangePpm
            );
    }

    public static string ClassifyAirQualityCategory(double estimatedIaqIndex) =>
        estimatedIaqIndex switch
        {
            <= MeterologyConstants.GasQualityCategoryExcellentMaximumIndex => "Excellent",
            <= MeterologyConstants.GasQualityCategoryGoodMaximumIndex => "Good",
            <= MeterologyConstants.GasQualityCategoryModerateMaximumIndex => "Moderate",
            <= MeterologyConstants.GasQualityCategoryUnhealthyMaximumIndex => "Unhealthy",
            _ => "Very Unhealthy",
        };

    public static string ClassifyDewPointComfort(double dewPointC) =>
        dewPointC switch
        {
            < MeterologyConstants.DewPointComfortDryThresholdC => "Dry",
            < MeterologyConstants.DewPointComfortComfortableThresholdC => "Comfortable",
            < MeterologyConstants.DewPointComfortHumidThresholdC => "Humid",
            < MeterologyConstants.DewPointComfortMuggyThresholdC => "Muggy",
            _ => "Oppressive",
        };

    public static string ClassifyIndoorComfortZone(double temperatureC, double relativeHumidityPercent)
    {
        if (temperatureC < MeterologyConstants.ComfortTemperatureLowerC)
        {
            return "Cool";
        }

        if (temperatureC > MeterologyConstants.ComfortTemperatureUpperC)
        {
            return "Warm";
        }

        if (relativeHumidityPercent < MeterologyConstants.ComfortHumidityLowerPercent)
        {
            return "Dry";
        }

        if (relativeHumidityPercent > MeterologyConstants.ComfortHumidityUpperPercent)
        {
            return "Humid";
        }

        return "Comfortable";
    }

    public static double CalculateHumidifierControlErrorPercent(
        double relativeHumidityPercent,
        double targetHumidityPercent = MeterologyConstants.ComfortTargetHumidityPercent
    ) => Math.Max(0.0, targetHumidityPercent - relativeHumidityPercent);

    public static double CalculateDehumidifierControlErrorPercent(
        double relativeHumidityPercent,
        double targetHumidityPercent = MeterologyConstants.ComfortTargetHumidityPercent
    ) => Math.Max(0.0, relativeHumidityPercent - targetHumidityPercent);

    public static double CalculateApproximateCloudBaseM(double temperatureC, double dewPointC) =>
        Math.Max(0.0, MeterologyConstants.LiftedCondensationLevelMetersPerDegreeCelsius * (temperatureC - dewPointC));

    public static double CalculateCondensationRiskPercent(double surfaceTemperatureC, double dewPointC)
    {
        double condensationRiskSignal =
            (dewPointC - surfaceTemperatureC + MeterologyConstants.CondensationRiskMarginScaleC)
            / MeterologyConstants.CondensationRiskMarginScaleC;
        return Math.Clamp(condensationRiskSignal * MeterologyConstants.PercentScale, 0.0, 100.0);
    }

    public static string ClassifyPressureTendency(double pressureTrendHPaPerHour)
    {
        if (pressureTrendHPaPerHour <= -MeterologyConstants.PressureTendencyStrongThresholdHPaPerHour)
        {
            return "Falling Fast";
        }

        if (pressureTrendHPaPerHour < -MeterologyConstants.PressureTendencySteadyThresholdHPaPerHour)
        {
            return "Falling";
        }

        if (pressureTrendHPaPerHour >= MeterologyConstants.PressureTendencyStrongThresholdHPaPerHour)
        {
            return "Rising Fast";
        }

        if (pressureTrendHPaPerHour > MeterologyConstants.PressureTendencySteadyThresholdHPaPerHour)
        {
            return "Rising";
        }

        return "Steady";
    }

    public static double CalculatePressureAnomalyHPa(double pressureHPa, double baselinePressureHPa) =>
        pressureHPa - baselinePressureHPa;

    public static string ClassifyShortRangeWeatherNowcast(
        double pressureTrendHPaPerHour,
        double pressureAnomalyHPa,
        double? relativeHumidityPercent = null
    )
    {
        if (
            pressureTrendHPaPerHour <= -MeterologyConstants.PressureTendencySteadyThresholdHPaPerHour
            || pressureAnomalyHPa <= -MeterologyConstants.PressureAnomalyStrongThresholdHPa
        )
        {
            return relativeHumidityPercent is >= 70.0 ? "Deteriorating / Rain Risk" : "Deteriorating";
        }

        if (
            pressureTrendHPaPerHour >= MeterologyConstants.PressureTendencySteadyThresholdHPaPerHour
            || pressureAnomalyHPa >= MeterologyConstants.PressureAnomalyStrongThresholdHPa
        )
        {
            return "Improving";
        }

        return "Stable";
    }

    public static double CalculateVentilationAirChangesPerHour(double decayRatePerHour) => decayRatePerHour;

    public static double CalculateVentilationAirflowM3PerHour(double roomVolumeM3, double decayRatePerHour) =>
        roomVolumeM3 * decayRatePerHour;

    public static bool IsCondensationRisk(double surfaceTemperatureC, double dewPointC) =>
        surfaceTemperatureC <= dewPointC;

    private static double CalculateSaturationVaporPressureOverLiquidHPa(double temperatureC) =>
        MeterologyConstants.MagnusBaseVaporPressureHPa
        * Math.Exp(
            (MeterologyConstants.MagnusLiquidCoefficientA * temperatureC)
                / (MeterologyConstants.MagnusLiquidCoefficientB + temperatureC)
        );

    private static double CalculateSaturationVaporPressureOverIceHPa(double temperatureC) =>
        MeterologyConstants.MagnusBaseVaporPressureHPa
        * Math.Exp(
            (MeterologyConstants.MagnusIceCoefficientA * temperatureC)
                / (MeterologyConstants.MagnusIceCoefficientB + temperatureC)
        );

    private static double? CalculateDewPointC(double actualVaporPressureHPa)
    {
        if (actualVaporPressureHPa <= 0.0)
        {
            return null;
        }

        double gamma = Math.Log(actualVaporPressureHPa / MeterologyConstants.MagnusBaseVaporPressureHPa);
        double gammaDenominator = MeterologyConstants.MagnusLiquidCoefficientA - gamma;
        return Math.Abs(gammaDenominator) < double.Epsilon
            ? null
            : (MeterologyConstants.MagnusLiquidCoefficientB * gamma) / gammaDenominator;
    }

    private static double? CalculateFrostPointC(double actualVaporPressureHPa)
    {
        // Frost point is the ice-equilibrium point and only exists at or below 0 C.
        if (actualVaporPressureHPa <= 0.0 || actualVaporPressureHPa > MeterologyConstants.MagnusBaseVaporPressureHPa)
        {
            return null;
        }

        double gamma = Math.Log(actualVaporPressureHPa / MeterologyConstants.MagnusBaseVaporPressureHPa);
        double gammaDenominator = MeterologyConstants.MagnusIceCoefficientA - gamma;
        return Math.Abs(gammaDenominator) < double.Epsilon
            ? null
            : (MeterologyConstants.MagnusIceCoefficientB * gamma) / gammaDenominator;
    }

    private static double CalculateAbsoluteHumidityGM3(double actualVaporPressureHPa, double temperatureKelvin)
    {
        double actualVaporPressurePa = actualVaporPressureHPa * MeterologyConstants.HectoPascalsToPascals;
        double waterVaporDensityKgM3 =
            actualVaporPressurePa / (MeterologyConstants.WaterVaporSpecificGasConstantJPerKgK * temperatureKelvin);
        return waterVaporDensityKgM3 * MeterologyConstants.GramsPerKilogram;
    }

    private static double CalculateMixingRatioKgKg(double actualVaporPressureHPa, double pressureHPa) =>
        (MeterologyConstants.WaterVaporGasConstantRatio * actualVaporPressureHPa)
        / (pressureHPa - actualVaporPressureHPa);

    private static double CalculateVirtualTemperatureKelvin(double temperatureKelvin, double mixingRatioKgKg) =>
        temperatureKelvin
        * ((1.0 + (mixingRatioKgKg / MeterologyConstants.WaterVaporGasConstantRatio)) / (1.0 + mixingRatioKgKg));

    private static double CalculatePressureAltitudeM(double pressureHPa) =>
        MeterologyConstants.PressureAltitudeScaleHeightM
        * (
            1.0
            - Math.Pow(
                pressureHPa / MeterologyConstants.StandardSeaLevelPressureHPa,
                MeterologyConstants.PressureAltitudeExponent
            )
        );

    private static double CalculateDensityAltitudeM(double moistAirDensityKgM3) =>
        (MeterologyConstants.StandardSeaLevelTemperatureK / MeterologyConstants.StandardTemperatureLapseRateKPerM)
        * (
            1.0
            - Math.Pow(
                moistAirDensityKgM3 / MeterologyConstants.StandardSeaLevelDensityKgPerM3,
                MeterologyConstants.DensityAltitudeExponent
            )
        );

    private static double CalculateEquivalentPotentialTemperatureKelvin(
        double temperatureKelvin,
        double pressureHPa,
        double dewPointKelvin,
        double mixingRatioKgKg
    )
    {
        double liftedCondensationLevelTemperatureKelvin =
            1.0
                / (
                    (1.0 / (dewPointKelvin - MeterologyConstants.BoltonLclTemperatureOffsetK))
                    + (Math.Log(temperatureKelvin / dewPointKelvin) / MeterologyConstants.BoltonLclTemperatureLogScale)
                )
            + MeterologyConstants.BoltonLclTemperatureOffsetK;
        double pressureExponent =
            MeterologyConstants.BoltonEquivalentPotentialPressureExponent
            * (1.0 - MeterologyConstants.BoltonEquivalentPotentialPressureMoistureCorrection * mixingRatioKgKg);
        double moistureExponent =
            (
                MeterologyConstants.BoltonEquivalentPotentialTemperatureFactorK
                    / liftedCondensationLevelTemperatureKelvin
                - MeterologyConstants.BoltonEquivalentPotentialTemperatureOffset
            )
            * mixingRatioKgKg
            * (1.0 + MeterologyConstants.BoltonEquivalentPotentialTemperatureMixingCorrection * mixingRatioKgKg);

        return temperatureKelvin
            * Math.Pow(MeterologyConstants.StandardReferencePressureHPa / pressureHPa, pressureExponent)
            * Math.Exp(moistureExponent);
    }

    private static double? CalculateWetBulbPotentialTemperatureFromEquivalentPotentialTemperatureK(
        double equivalentPotentialTemperatureK
    )
    {
        double lowerBoundCelsius = MeterologyConstants.WetBulbPotentialTemperatureMinimumC;
        double upperBoundCelsius = MeterologyConstants.WetBulbPotentialTemperatureMaximumC;
        double lowerBoundEquivalentPotentialTemperatureK = CalculateSaturatedEquivalentPotentialTemperatureK(
            lowerBoundCelsius
        );
        double upperBoundEquivalentPotentialTemperatureK = CalculateSaturatedEquivalentPotentialTemperatureK(
            upperBoundCelsius
        );

        if (
            equivalentPotentialTemperatureK < lowerBoundEquivalentPotentialTemperatureK
            || equivalentPotentialTemperatureK > upperBoundEquivalentPotentialTemperatureK
        )
        {
            return null;
        }

        for (
            int iterationIndex = 0;
            iterationIndex < MeterologyConstants.WetBulbPotentialTemperatureSolverIterations;
            iterationIndex++
        )
        {
            double midpointCelsius = (lowerBoundCelsius + upperBoundCelsius) / 2.0;
            double midpointEquivalentPotentialTemperatureK = CalculateSaturatedEquivalentPotentialTemperatureK(
                midpointCelsius
            );

            if (midpointEquivalentPotentialTemperatureK < equivalentPotentialTemperatureK)
            {
                lowerBoundCelsius = midpointCelsius;
            }
            else
            {
                upperBoundCelsius = midpointCelsius;
            }
        }

        return ((lowerBoundCelsius + upperBoundCelsius) / 2.0) + MeterologyConstants.KelvinOffsetCelsius;
    }

    private static double CalculateSaturatedEquivalentPotentialTemperatureK(double saturationTemperatureC)
    {
        double saturationPressureHPa = MeterologyConstants.StandardReferencePressureHPa;
        double saturationVaporPressureHPa = CalculateSaturationVaporPressureOverLiquidHPa(saturationTemperatureC);
        double saturationMixingRatioKgKg = CalculateMixingRatioKgKg(saturationVaporPressureHPa, saturationPressureHPa);
        double saturationTemperatureKelvin = saturationTemperatureC + MeterologyConstants.KelvinOffsetCelsius;

        return CalculateEquivalentPotentialTemperatureKelvin(
            saturationTemperatureKelvin,
            saturationPressureHPa,
            saturationTemperatureKelvin,
            saturationMixingRatioKgKg
        );
    }

    private static double CalculateGasScorePercent(
        double gasResistanceOhms,
        double relativeHumidityPercent,
        double gasBaselineOhms
    )
    {
        double clampedRelativeHumidityPercent = Math.Clamp(
            relativeHumidityPercent,
            0.0,
            MeterologyConstants.PercentScale
        );
        double humidityOffsetPercent = clampedRelativeHumidityPercent - MeterologyConstants.IdealComfortHumidityPercent;
        double humidityScoreRatio =
            humidityOffsetPercent > 0.0
                ? (
                    (
                        MeterologyConstants.PercentScale
                        - MeterologyConstants.IdealComfortHumidityPercent
                        - humidityOffsetPercent
                    ) / (MeterologyConstants.PercentScale - MeterologyConstants.IdealComfortHumidityPercent)
                )
                : (
                    (MeterologyConstants.IdealComfortHumidityPercent + humidityOffsetPercent)
                    / MeterologyConstants.IdealComfortHumidityPercent
                );
        double weightedHumidityScorePercent =
            Math.Clamp(humidityScoreRatio, 0.0, 1.0)
            * MeterologyConstants.HumidityScoreWeight
            * MeterologyConstants.PercentScale;
        double weightedGasScorePercent =
            Math.Clamp(gasResistanceOhms / gasBaselineOhms, 0.0, 1.0)
            * MeterologyConstants.GasScoreWeight
            * MeterologyConstants.PercentScale;

        return Math.Clamp(
            weightedHumidityScorePercent + weightedGasScorePercent,
            0.0,
            MeterologyConstants.PercentScale
        );
    }

    private static double? CalculateWetBulbTemperatureC(double temperatureC, double relativeHumidityPercent) =>
        temperatureC
            * Math.Atan(
                MeterologyConstants.WetBulbArcTangentScale
                    * Math.Sqrt(relativeHumidityPercent + MeterologyConstants.WetBulbSqrtHumidityOffset)
            )
        + Math.Atan(temperatureC + relativeHumidityPercent)
        - Math.Atan(relativeHumidityPercent - MeterologyConstants.WetBulbHumidityShift)
        + (
            MeterologyConstants.WetBulbPowerScale
            * Math.Pow(relativeHumidityPercent, MeterologyConstants.WetBulbPowerExponent)
            * Math.Atan(MeterologyConstants.WetBulbHumidityArcTangentScale * relativeHumidityPercent)
        )
        - MeterologyConstants.WetBulbOffsetCelsius;

    private static double? CalculateHeatIndexC(double temperatureC, double relativeHumidityPercent)
    {
        double temperatureF = ConvertCelsiusToFahrenheit(temperatureC);
        double simpleHeatIndexF =
            0.5
            * (
                temperatureF
                + MeterologyConstants.HeatIndexSimpleBaseline
                + (
                    (temperatureF - MeterologyConstants.HeatIndexSimpleTemperatureOffsetF)
                    * MeterologyConstants.HeatIndexSimpleTemperatureScale
                )
                + (relativeHumidityPercent * MeterologyConstants.HeatIndexSimpleHumidityScale)
            );
        double averagedSimpleHeatIndexF = (simpleHeatIndexF + temperatureF) / 2.0;

        if (averagedSimpleHeatIndexF < MeterologyConstants.HeatIndexFullRegressionMinimumF)
        {
            return ConvertFahrenheitToCelsius(averagedSimpleHeatIndexF);
        }

        double heatIndexF =
            MeterologyConstants.HeatIndexRothfuszCoefficient0
            + (MeterologyConstants.HeatIndexRothfuszCoefficient1 * temperatureF)
            + (MeterologyConstants.HeatIndexRothfuszCoefficient2 * relativeHumidityPercent)
            + (MeterologyConstants.HeatIndexRothfuszCoefficient3 * temperatureF * relativeHumidityPercent)
            + (MeterologyConstants.HeatIndexRothfuszCoefficient4 * temperatureF * temperatureF)
            + (MeterologyConstants.HeatIndexRothfuszCoefficient5 * relativeHumidityPercent * relativeHumidityPercent)
            + (
                MeterologyConstants.HeatIndexRothfuszCoefficient6
                * temperatureF
                * temperatureF
                * relativeHumidityPercent
            )
            + (
                MeterologyConstants.HeatIndexRothfuszCoefficient7
                * temperatureF
                * relativeHumidityPercent
                * relativeHumidityPercent
            )
            + (
                MeterologyConstants.HeatIndexRothfuszCoefficient8
                * temperatureF
                * temperatureF
                * relativeHumidityPercent
                * relativeHumidityPercent
            );

        if (
            relativeHumidityPercent < MeterologyConstants.HeatIndexLowHumidityThresholdPercent
            && temperatureF
                is >= MeterologyConstants.HeatIndexFullRegressionMinimumF
                    and <= MeterologyConstants.HeatIndexLowHumidityMaximumF
        )
        {
            double lowHumidityAdjustment =
                (MeterologyConstants.HeatIndexLowHumidityThresholdPercent - relativeHumidityPercent)
                / 4.0
                * Math.Sqrt(
                    (
                        MeterologyConstants.HeatIndexAdjustmentLowTemperatureRangeF
                        - Math.Abs(temperatureF - MeterologyConstants.HeatIndexAdjustmentLowTemperaturePivotF)
                    ) / MeterologyConstants.HeatIndexAdjustmentLowTemperatureRangeF
                );
            heatIndexF -= lowHumidityAdjustment;
        }
        else if (
            relativeHumidityPercent > MeterologyConstants.HeatIndexHighHumidityThresholdPercent
            && temperatureF
                is >= MeterologyConstants.HeatIndexFullRegressionMinimumF
                    and <= MeterologyConstants.HeatIndexHighHumidityMaximumF
        )
        {
            double highHumidityAdjustment =
                (relativeHumidityPercent - MeterologyConstants.HeatIndexHighHumidityThresholdPercent)
                / 10.0
                * (MeterologyConstants.HeatIndexAdjustmentHighTemperaturePivotF - temperatureF)
                / 5.0;
            heatIndexF += highHumidityAdjustment;
        }

        return ConvertFahrenheitToCelsius(heatIndexF);
    }

    private static double CalculateHumidexC(double temperatureC, double dewPointC)
    {
        double dewPointKelvin = dewPointC + MeterologyConstants.HumidexKelvinOffsetCelsius;
        double humidexVaporPressureHPa =
            MeterologyConstants.HumidexBaseVaporPressureHPa
            * Math.Exp(
                MeterologyConstants.HumidexExponentFactorK
                    * ((1.0 / MeterologyConstants.HumidexKelvinOffsetCelsius) - (1.0 / dewPointKelvin))
            );

        return temperatureC
            + (
                MeterologyConstants.HumidexCoefficient * (humidexVaporPressureHPa - MeterologyConstants.HumidexBaseline)
            );
    }

    private static double? CalculateBoilingPointC(double? pressureHPa)
    {
        if (pressureHPa is null or <= 0.0)
        {
            return null;
        }

        double logarithmicPressureRatio = Math.Log(pressureHPa.Value / MeterologyConstants.MagnusBaseVaporPressureHPa);
        double denominator = MeterologyConstants.MagnusLiquidCoefficientA - logarithmicPressureRatio;
        return Math.Abs(denominator) < double.Epsilon
            ? null
            : (MeterologyConstants.MagnusLiquidCoefficientB * logarithmicPressureRatio) / denominator;
    }

    private static double CalculateDynamicViscosityForKelvinPaS(double temperatureKelvin) =>
        MeterologyConstants.SutherlandReferenceDynamicViscosityPaS
        * Math.Pow(temperatureKelvin / MeterologyConstants.SutherlandReferenceTemperatureK, 1.5)
        * (
            (MeterologyConstants.SutherlandReferenceTemperatureK + MeterologyConstants.SutherlandConstantK)
            / (temperatureKelvin + MeterologyConstants.SutherlandConstantK)
        );

    private static double CalculateThermalConductivityForKelvinWPerMK(double temperatureKelvin) =>
        MeterologyConstants.ThermalConductivityReferenceWPerMK
        * Math.Pow(
            temperatureKelvin / MeterologyConstants.ThermalConductivityReferenceTemperatureK,
            MeterologyConstants.ThermalConductivityTemperatureExponent
        );

    private static double CalculateRadioRefractivityForKelvinN(
        double pressureHPa,
        double actualVaporPressureHPa,
        double temperatureKelvin
    ) =>
        (MeterologyConstants.RadioRefractivityDryAirCoefficient * pressureHPa / temperatureKelvin)
        + (
            MeterologyConstants.RadioRefractivityWaterVaporCoefficient
            * actualVaporPressureHPa
            / (temperatureKelvin * temperatureKelvin)
        );

    private static double ConvertCelsiusToFahrenheit(double temperatureC) =>
        (temperatureC * MeterologyConstants.FahrenheitScale) + MeterologyConstants.FahrenheitOffset;

    private static double ConvertFahrenheitToCelsius(double temperatureF) =>
        (temperatureF - MeterologyConstants.FahrenheitOffset) * MeterologyConstants.CelsiusPerFahrenheitDegree;
}
