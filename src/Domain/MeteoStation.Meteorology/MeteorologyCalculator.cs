namespace MeteoStation.Meteorology;

public static class MeteorologyCalculator
{
    public static MeteorologyState Calculate(
        in MeteorologyInput input,
        double gasBaselineOhms = MeteorologyConstants.DefaultGasBaselineOhms
    )
    {
        var state = new MeteorologyState();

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

    private static MeteorologyState CalculateThermodynamicState(
        in MeteorologyInput input,
        MeteorologyState state,
        double temperatureC,
        double relativeHumidityPercent
    )
    {
        double temperatureKelvin = temperatureC + MeteorologyConstants.KelvinOffsetCelsius;
        if (temperatureKelvin <= 0.0)
        {
            return state;
        }

        double clampedRelativeHumidityPercent = Math.Clamp(
            relativeHumidityPercent,
            0.0,
            MeteorologyConstants.PercentScale
        );
        double relativeHumidityRatio = clampedRelativeHumidityPercent / MeteorologyConstants.PercentScale;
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

    private static MeteorologyState CalculateMoistAirPressureState(
        MeteorologyState state,
        double temperatureC,
        double temperatureKelvin,
        double saturationVaporPressureHPa,
        double actualVaporPressureHPa,
        double? dewPointC,
        double pressureHPa
    )
    {
        double dryAirPartialPressureHPa = pressureHPa - actualVaporPressureHPa;
        double actualPressurePa = pressureHPa * MeteorologyConstants.HectoPascalsToPascals;
        double dryAirPartialPressurePa = dryAirPartialPressureHPa * MeteorologyConstants.HectoPascalsToPascals;
        double actualVaporPressurePa = actualVaporPressureHPa * MeteorologyConstants.HectoPascalsToPascals;
        double mixingRatioKgKg = CalculateMixingRatioKgKg(actualVaporPressureHPa, pressureHPa);
        double specificHumidityKgKg = mixingRatioKgKg / (1.0 + mixingRatioKgKg);
        double saturationMixingRatioKgKg = CalculateMixingRatioKgKg(saturationVaporPressureHPa, pressureHPa);
        double virtualTemperatureKelvin = CalculateVirtualTemperatureKelvin(temperatureKelvin, mixingRatioKgKg);
        double dryAirDensityKgM3 =
            dryAirPartialPressurePa / (MeteorologyConstants.DryAirSpecificGasConstantJPerKgK * temperatureKelvin);
        double moistAirDensityKgM3 =
            actualPressurePa / (MeteorologyConstants.DryAirSpecificGasConstantJPerKgK * virtualTemperatureKelvin);
        double potentialTemperatureK =
            temperatureKelvin
            * Math.Pow(
                MeteorologyConstants.StandardReferencePressureHPa / pressureHPa,
                MeteorologyConstants.PotentialTemperatureExponent
            );
        double virtualPotentialTemperatureK =
            virtualTemperatureKelvin
            * Math.Pow(
                MeteorologyConstants.StandardReferencePressureHPa / pressureHPa,
                MeteorologyConstants.PotentialTemperatureExponent
            );
        double equivalentPotentialTemperatureK = dewPointC is null
            ? potentialTemperatureK
            : CalculateEquivalentPotentialTemperatureKelvin(
                temperatureKelvin,
                pressureHPa,
                dewPointC.Value + MeteorologyConstants.KelvinOffsetCelsius,
                mixingRatioKgKg
            );
        double? wetBulbPotentialTemperatureK = CalculateWetBulbPotentialTemperatureFromEquivalentPotentialTemperatureK(
            equivalentPotentialTemperatureK
        );
        double latentEnthalpyKJKg =
            (mixingRatioKgKg * MeteorologyConstants.LatentHeatOfVaporizationJPerKg)
            / MeteorologyConstants.GramsPerKilogram;
        double sensibleEnthalpyKJKg =
            (
                MeteorologyConstants.DryAirSpecificHeatJPerKgK * temperatureC
                + mixingRatioKgKg * (MeteorologyConstants.WaterVaporSpecificHeatJPerKgK * temperatureC)
            ) / MeteorologyConstants.GramsPerKilogram;
        double specificEnthalpyKJKg = sensibleEnthalpyKJKg + latentEnthalpyKJKg;
        double moistAirSpecificHeatJPerKgK =
            ((1.0 - specificHumidityKgKg) * MeteorologyConstants.DryAirSpecificHeatJPerKgK)
            + (specificHumidityKgKg * MeteorologyConstants.WaterVaporSpecificHeatJPerKgK);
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
            actualPressurePa / (MeteorologyConstants.UniversalGasConstantJPerMolK * temperatureKelvin);
        double waterVaporMolarDensityMolM3 =
            actualVaporPressurePa / (MeteorologyConstants.UniversalGasConstantJPerMolK * temperatureKelvin);
        double waterVaporMoleFraction = actualVaporPressureHPa / pressureHPa;
        double dryAirMoleFraction = 1.0 - waterVaporMoleFraction;
        double waterVaporMoleculesPerM3 = waterVaporMolarDensityMolM3 * MeteorologyConstants.AvogadroConstantPerMol;
        double meanMolarMassGPerMol =
            (dryAirMoleFraction * MeteorologyConstants.DryAirMolarMassGPerMol)
            + (waterVaporMoleFraction * MeteorologyConstants.WaterVaporMolarMassGPerMol);
        double pressureAltitudeM = CalculatePressureAltitudeM(pressureHPa);
        double densityAltitudeM = CalculateDensityAltitudeM(moistAirDensityKgM3);
        double relativeAirDensityPercent =
            (moistAirDensityKgM3 / MeteorologyConstants.StandardSeaLevelDensityKgPerM3)
            * MeteorologyConstants.PercentScale;
        double radioRefractivityN = CalculateRadioRefractivityForKelvinN(
            pressureHPa,
            actualVaporPressureHPa,
            temperatureKelvin
        );

        return state with
        {
            MixingRatioGKg = mixingRatioKgKg * MeteorologyConstants.GramsPerKilogram,
            SaturationMixingRatioGKg = saturationMixingRatioKgKg * MeteorologyConstants.GramsPerKilogram,
            SpecificHumidityGKg = specificHumidityKgKg * MeteorologyConstants.GramsPerKilogram,
            DryAirPartialPressureHPa = dryAirPartialPressureHPa,
            DryAirDensityKgM3 = dryAirDensityKgM3,
            MoistAirDensityKgM3 = moistAirDensityKgM3,
            VirtualTemperatureC = virtualTemperatureKelvin - MeteorologyConstants.KelvinOffsetCelsius,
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
            OxygenPartialPressureHPa = MeteorologyConstants.DryAirOxygenMoleFraction * dryAirPartialPressureHPa,
            LiftedCondensationLevelM = dewPointC is null
                ? null
                : Math.Max(
                    0.0,
                    MeteorologyConstants.LiftedCondensationLevelMetersPerDegreeCelsius
                        * (temperatureC - dewPointC.Value)
                ),
            PressureAltitudeM = pressureAltitudeM,
            DensityAltitudeM = densityAltitudeM,
            RelativeAirDensityPercent = relativeAirDensityPercent,
            RadioRefractivityN = radioRefractivityN,
            RefractiveIndex = 1.0 + (radioRefractivityN * MeteorologyConstants.RefractivityToRefractiveIndexScale),
        };
    }

    private static MeteorologyState CalculateGasState(
        in MeteorologyInput input,
        MeteorologyState state,
        double gasBaselineOhms
    )
    {
        if (input.GasResistanceOhms is not double gasResistanceOhms || gasResistanceOhms <= 0.0)
        {
            return state;
        }

        double gasConductanceMicroSiemens = MeteorologyConstants.MicroSiemensPerSiemens / gasResistanceOhms;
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
            Math.Clamp(gasBaselineRatio, 0.0, 1.0) * MeteorologyConstants.PercentScale;
        double gasLoadPercent = Math.Clamp(1.0 - gasBaselineRatio, 0.0, 1.0) * MeteorologyConstants.PercentScale;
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
            (actualVaporPressureHPa / targetSaturationVaporPressureHPa) * MeteorologyConstants.PercentScale,
            0.0,
            MeteorologyConstants.PercentScale
        );
    }

    public static double CalculateSeaLevelPressureHPa(
        double stationPressureHPa,
        double elevationM,
        double meanVirtualTemperatureC
    )
    {
        double meanVirtualTemperatureK = meanVirtualTemperatureC + MeteorologyConstants.KelvinOffsetCelsius;
        return stationPressureHPa
            * Math.Exp(
                (MeteorologyConstants.StandardGravityMps2 * elevationM)
                    / (MeteorologyConstants.DryAirSpecificGasConstantJPerKgK * meanVirtualTemperatureK)
            );
    }

    public static double CalculateRelativeVerticalDisplacementM(
        double initialPressureHPa,
        double currentPressureHPa,
        double meanVirtualTemperatureC
    )
    {
        double meanVirtualTemperatureK = meanVirtualTemperatureC + MeteorologyConstants.KelvinOffsetCelsius;
        return (MeteorologyConstants.DryAirSpecificGasConstantJPerKgK * meanVirtualTemperatureK)
            / MeteorologyConstants.StandardGravityMps2
            * Math.Log(initialPressureHPa / currentPressureHPa);
    }

    public static double CalculateVerticalSpeedMps(
        double pressureTrendHPaPerHour,
        double pressureHPa,
        double virtualTemperatureC
    )
    {
        double pressureTrendHPaPerSecond = pressureTrendHPaPerHour / MeteorologyConstants.SecondsPerHour;
        double virtualTemperatureK = virtualTemperatureC + MeteorologyConstants.KelvinOffsetCelsius;
        return -(MeteorologyConstants.DryAirSpecificGasConstantJPerKgK * virtualTemperatureK)
            / (MeteorologyConstants.StandardGravityMps2 * pressureHPa)
            * pressureTrendHPaPerSecond;
    }

    public static double CalculateMoistStaticEnergyKJKg(double temperatureC, double specificHumidityGKg, double heightM)
    {
        double temperatureK = temperatureC + MeteorologyConstants.KelvinOffsetCelsius;
        double specificHumidityKgKg = specificHumidityGKg / MeteorologyConstants.GramsPerKilogram;
        double moistStaticEnergyJPerKg =
            (MeteorologyConstants.DryAirSpecificHeatJPerKgK * temperatureK)
            + (MeteorologyConstants.StandardGravityMps2 * heightM)
            + (MeteorologyConstants.LatentHeatOfVaporizationJPerKg * specificHumidityKgKg);

        return moistStaticEnergyJPerKg / MeteorologyConstants.GramsPerKilogram;
    }

    public static double CalculateEquivalentPotentialTemperatureK(
        double temperatureC,
        double pressureHPa,
        double dewPointC,
        double mixingRatioGKg
    )
    {
        double temperatureKelvin = temperatureC + MeteorologyConstants.KelvinOffsetCelsius;
        double dewPointKelvin = dewPointC + MeteorologyConstants.KelvinOffsetCelsius;
        double mixingRatioKgKg = mixingRatioGKg / MeteorologyConstants.GramsPerKilogram;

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
            MeteorologyConstants.ApparentTemperatureVaporPressureWeight * actualVaporPressureHPa
            - MeteorologyConstants.ApparentTemperatureCalmWindOffsetCelsius
        );

    public static double CalculateDynamicViscosityPaS(double temperatureC) =>
        CalculateDynamicViscosityForKelvinPaS(temperatureC + MeteorologyConstants.KelvinOffsetCelsius);

    public static double CalculateThermalConductivityWPerMK(double temperatureC) =>
        CalculateThermalConductivityForKelvinWPerMK(temperatureC + MeteorologyConstants.KelvinOffsetCelsius);

    public static double CalculateRadioRefractivityN(
        double pressureHPa,
        double actualVaporPressureHPa,
        double temperatureC
    ) =>
        CalculateRadioRefractivityForKelvinN(
            pressureHPa,
            actualVaporPressureHPa,
            temperatureC + MeteorologyConstants.KelvinOffsetCelsius
        );

    public static double CalculateStaticPressureForceN(double pressureHPa, double areaM2) =>
        pressureHPa * MeteorologyConstants.HectoPascalsToPascals * areaM2;

    public static double CalculateBuoyantForceN(double fluidDensityKgM3, double displacedVolumeM3) =>
        fluidDensityKgM3 * MeteorologyConstants.StandardGravityMps2 * displacedVolumeM3;

    public static double CalculateReynoldsNumber(
        double fluidDensityKgM3,
        double flowSpeedMps,
        double characteristicLengthM,
        double dynamicViscosityPaS
    ) => (fluidDensityKgM3 * flowSpeedMps * characteristicLengthM) / dynamicViscosityPaS;

    public static double CalculateEstimatedIaqIndex(double gasQualityScorePercent) =>
        Math.Clamp(
            (MeteorologyConstants.PercentScale - gasQualityScorePercent)
                * (MeteorologyConstants.IaqMaximumIndex / MeteorologyConstants.PercentScale),
            0.0,
            MeteorologyConstants.IaqMaximumIndex
        );

    public static double CalculateEstimatedEco2Ppm(double estimatedIaqIndex)
    {
        double normalizedIaqIndex = Math.Clamp(estimatedIaqIndex / MeteorologyConstants.IaqMaximumIndex, 0.0, 1.0);

        return MeteorologyConstants.EstimatedEco2BaselinePpm
            + (
                Math.Pow(normalizedIaqIndex, MeteorologyConstants.EstimatedEco2Exponent)
                * MeteorologyConstants.EstimatedEco2RangePpm
            );
    }

    public static double CalculateEstimatedBvocPpm(double estimatedIaqIndex)
    {
        double normalizedIaqIndex = Math.Clamp(estimatedIaqIndex / MeteorologyConstants.IaqMaximumIndex, 0.0, 1.0);

        return MeteorologyConstants.EstimatedBvocBaselinePpm
            + (
                Math.Pow(normalizedIaqIndex, MeteorologyConstants.EstimatedBvocExponent)
                * MeteorologyConstants.EstimatedBvocRangePpm
            );
    }

    public static string ClassifyAirQualityCategory(double estimatedIaqIndex) =>
        estimatedIaqIndex switch
        {
            <= MeteorologyConstants.GasQualityCategoryExcellentMaximumIndex => "Excellent",
            <= MeteorologyConstants.GasQualityCategoryGoodMaximumIndex => "Good",
            <= MeteorologyConstants.GasQualityCategoryModerateMaximumIndex => "Moderate",
            <= MeteorologyConstants.GasQualityCategoryUnhealthyMaximumIndex => "Unhealthy",
            _ => "Very Unhealthy",
        };

    public static string ClassifyDewPointComfort(double dewPointC) =>
        dewPointC switch
        {
            < MeteorologyConstants.DewPointComfortDryThresholdC => "Dry",
            < MeteorologyConstants.DewPointComfortComfortableThresholdC => "Comfortable",
            < MeteorologyConstants.DewPointComfortHumidThresholdC => "Humid",
            < MeteorologyConstants.DewPointComfortMuggyThresholdC => "Muggy",
            _ => "Oppressive",
        };

    public static string ClassifyIndoorComfortZone(double temperatureC, double relativeHumidityPercent)
    {
        if (temperatureC < MeteorologyConstants.ComfortTemperatureLowerC)
        {
            return "Cool";
        }

        if (temperatureC > MeteorologyConstants.ComfortTemperatureUpperC)
        {
            return "Warm";
        }

        if (relativeHumidityPercent < MeteorologyConstants.ComfortHumidityLowerPercent)
        {
            return "Dry";
        }

        if (relativeHumidityPercent > MeteorologyConstants.ComfortHumidityUpperPercent)
        {
            return "Humid";
        }

        return "Comfortable";
    }

    public static double CalculateHumidifierControlErrorPercent(
        double relativeHumidityPercent,
        double targetHumidityPercent = MeteorologyConstants.ComfortTargetHumidityPercent
    ) => Math.Max(0.0, targetHumidityPercent - relativeHumidityPercent);

    public static double CalculateDehumidifierControlErrorPercent(
        double relativeHumidityPercent,
        double targetHumidityPercent = MeteorologyConstants.ComfortTargetHumidityPercent
    ) => Math.Max(0.0, relativeHumidityPercent - targetHumidityPercent);

    public static double CalculateApproximateCloudBaseM(double temperatureC, double dewPointC) =>
        Math.Max(0.0, MeteorologyConstants.LiftedCondensationLevelMetersPerDegreeCelsius * (temperatureC - dewPointC));

    public static double CalculateCondensationRiskPercent(double surfaceTemperatureC, double dewPointC)
    {
        double condensationRiskSignal =
            (dewPointC - surfaceTemperatureC + MeteorologyConstants.CondensationRiskMarginScaleC)
            / MeteorologyConstants.CondensationRiskMarginScaleC;
        return Math.Clamp(condensationRiskSignal * MeteorologyConstants.PercentScale, 0.0, 100.0);
    }

    public static string ClassifyPressureTendency(double pressureTrendHPaPerHour)
    {
        if (pressureTrendHPaPerHour <= -MeteorologyConstants.PressureTendencyStrongThresholdHPaPerHour)
        {
            return "Falling Fast";
        }

        if (pressureTrendHPaPerHour < -MeteorologyConstants.PressureTendencySteadyThresholdHPaPerHour)
        {
            return "Falling";
        }

        if (pressureTrendHPaPerHour >= MeteorologyConstants.PressureTendencyStrongThresholdHPaPerHour)
        {
            return "Rising Fast";
        }

        if (pressureTrendHPaPerHour > MeteorologyConstants.PressureTendencySteadyThresholdHPaPerHour)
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
            pressureTrendHPaPerHour <= -MeteorologyConstants.PressureTendencySteadyThresholdHPaPerHour
            || pressureAnomalyHPa <= -MeteorologyConstants.PressureAnomalyStrongThresholdHPa
        )
        {
            return relativeHumidityPercent is >= 70.0 ? "Deteriorating / Rain Risk" : "Deteriorating";
        }

        if (
            pressureTrendHPaPerHour >= MeteorologyConstants.PressureTendencySteadyThresholdHPaPerHour
            || pressureAnomalyHPa >= MeteorologyConstants.PressureAnomalyStrongThresholdHPa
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
        MeteorologyConstants.MagnusBaseVaporPressureHPa
        * Math.Exp(
            (MeteorologyConstants.MagnusLiquidCoefficientA * temperatureC)
                / (MeteorologyConstants.MagnusLiquidCoefficientB + temperatureC)
        );

    private static double CalculateSaturationVaporPressureOverIceHPa(double temperatureC) =>
        MeteorologyConstants.MagnusBaseVaporPressureHPa
        * Math.Exp(
            (MeteorologyConstants.MagnusIceCoefficientA * temperatureC)
                / (MeteorologyConstants.MagnusIceCoefficientB + temperatureC)
        );

    private static double? CalculateDewPointC(double actualVaporPressureHPa)
    {
        if (actualVaporPressureHPa <= 0.0)
        {
            return null;
        }

        double gamma = Math.Log(actualVaporPressureHPa / MeteorologyConstants.MagnusBaseVaporPressureHPa);
        double gammaDenominator = MeteorologyConstants.MagnusLiquidCoefficientA - gamma;
        return Math.Abs(gammaDenominator) < double.Epsilon
            ? null
            : (MeteorologyConstants.MagnusLiquidCoefficientB * gamma) / gammaDenominator;
    }

    private static double? CalculateFrostPointC(double actualVaporPressureHPa)
    {
        // Frost point is the ice-equilibrium point and only exists at or below 0 C.
        if (actualVaporPressureHPa <= 0.0 || actualVaporPressureHPa > MeteorologyConstants.MagnusBaseVaporPressureHPa)
        {
            return null;
        }

        double gamma = Math.Log(actualVaporPressureHPa / MeteorologyConstants.MagnusBaseVaporPressureHPa);
        double gammaDenominator = MeteorologyConstants.MagnusIceCoefficientA - gamma;
        return Math.Abs(gammaDenominator) < double.Epsilon
            ? null
            : (MeteorologyConstants.MagnusIceCoefficientB * gamma) / gammaDenominator;
    }

    private static double CalculateAbsoluteHumidityGM3(double actualVaporPressureHPa, double temperatureKelvin)
    {
        double actualVaporPressurePa = actualVaporPressureHPa * MeteorologyConstants.HectoPascalsToPascals;
        double waterVaporDensityKgM3 =
            actualVaporPressurePa / (MeteorologyConstants.WaterVaporSpecificGasConstantJPerKgK * temperatureKelvin);
        return waterVaporDensityKgM3 * MeteorologyConstants.GramsPerKilogram;
    }

    private static double CalculateMixingRatioKgKg(double actualVaporPressureHPa, double pressureHPa) =>
        (MeteorologyConstants.WaterVaporGasConstantRatio * actualVaporPressureHPa)
        / (pressureHPa - actualVaporPressureHPa);

    private static double CalculateVirtualTemperatureKelvin(double temperatureKelvin, double mixingRatioKgKg) =>
        temperatureKelvin
        * ((1.0 + (mixingRatioKgKg / MeteorologyConstants.WaterVaporGasConstantRatio)) / (1.0 + mixingRatioKgKg));

    private static double CalculatePressureAltitudeM(double pressureHPa) =>
        MeteorologyConstants.PressureAltitudeScaleHeightM
        * (
            1.0
            - Math.Pow(
                pressureHPa / MeteorologyConstants.StandardSeaLevelPressureHPa,
                MeteorologyConstants.PressureAltitudeExponent
            )
        );

    private static double CalculateDensityAltitudeM(double moistAirDensityKgM3) =>
        (MeteorologyConstants.StandardSeaLevelTemperatureK / MeteorologyConstants.StandardTemperatureLapseRateKPerM)
        * (
            1.0
            - Math.Pow(
                moistAirDensityKgM3 / MeteorologyConstants.StandardSeaLevelDensityKgPerM3,
                MeteorologyConstants.DensityAltitudeExponent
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
                    (1.0 / (dewPointKelvin - MeteorologyConstants.BoltonLclTemperatureOffsetK))
                    + (Math.Log(temperatureKelvin / dewPointKelvin) / MeteorologyConstants.BoltonLclTemperatureLogScale)
                )
            + MeteorologyConstants.BoltonLclTemperatureOffsetK;
        double pressureExponent =
            MeteorologyConstants.BoltonEquivalentPotentialPressureExponent
            * (1.0 - MeteorologyConstants.BoltonEquivalentPotentialPressureMoistureCorrection * mixingRatioKgKg);
        double moistureExponent =
            (
                MeteorologyConstants.BoltonEquivalentPotentialTemperatureFactorK
                    / liftedCondensationLevelTemperatureKelvin
                - MeteorologyConstants.BoltonEquivalentPotentialTemperatureOffset
            )
            * mixingRatioKgKg
            * (1.0 + MeteorologyConstants.BoltonEquivalentPotentialTemperatureMixingCorrection * mixingRatioKgKg);

        return temperatureKelvin
            * Math.Pow(MeteorologyConstants.StandardReferencePressureHPa / pressureHPa, pressureExponent)
            * Math.Exp(moistureExponent);
    }

    private static double? CalculateWetBulbPotentialTemperatureFromEquivalentPotentialTemperatureK(
        double equivalentPotentialTemperatureK
    )
    {
        double lowerBoundCelsius = MeteorologyConstants.WetBulbPotentialTemperatureMinimumC;
        double upperBoundCelsius = MeteorologyConstants.WetBulbPotentialTemperatureMaximumC;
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
            iterationIndex < MeteorologyConstants.WetBulbPotentialTemperatureSolverIterations;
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

        return ((lowerBoundCelsius + upperBoundCelsius) / 2.0) + MeteorologyConstants.KelvinOffsetCelsius;
    }

    private static double CalculateSaturatedEquivalentPotentialTemperatureK(double saturationTemperatureC)
    {
        double saturationPressureHPa = MeteorologyConstants.StandardReferencePressureHPa;
        double saturationVaporPressureHPa = CalculateSaturationVaporPressureOverLiquidHPa(saturationTemperatureC);
        double saturationMixingRatioKgKg = CalculateMixingRatioKgKg(saturationVaporPressureHPa, saturationPressureHPa);
        double saturationTemperatureKelvin = saturationTemperatureC + MeteorologyConstants.KelvinOffsetCelsius;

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
            MeteorologyConstants.PercentScale
        );
        double humidityOffsetPercent =
            clampedRelativeHumidityPercent - MeteorologyConstants.IdealComfortHumidityPercent;
        double humidityScoreRatio =
            humidityOffsetPercent > 0.0
                ? (
                    (
                        MeteorologyConstants.PercentScale
                        - MeteorologyConstants.IdealComfortHumidityPercent
                        - humidityOffsetPercent
                    ) / (MeteorologyConstants.PercentScale - MeteorologyConstants.IdealComfortHumidityPercent)
                )
                : (
                    (MeteorologyConstants.IdealComfortHumidityPercent + humidityOffsetPercent)
                    / MeteorologyConstants.IdealComfortHumidityPercent
                );
        double weightedHumidityScorePercent =
            Math.Clamp(humidityScoreRatio, 0.0, 1.0)
            * MeteorologyConstants.HumidityScoreWeight
            * MeteorologyConstants.PercentScale;
        double weightedGasScorePercent =
            Math.Clamp(gasResistanceOhms / gasBaselineOhms, 0.0, 1.0)
            * MeteorologyConstants.GasScoreWeight
            * MeteorologyConstants.PercentScale;

        return Math.Clamp(
            weightedHumidityScorePercent + weightedGasScorePercent,
            0.0,
            MeteorologyConstants.PercentScale
        );
    }

    private static double? CalculateWetBulbTemperatureC(double temperatureC, double relativeHumidityPercent) =>
        temperatureC
            * Math.Atan(
                MeteorologyConstants.WetBulbArcTangentScale
                    * Math.Sqrt(relativeHumidityPercent + MeteorologyConstants.WetBulbSqrtHumidityOffset)
            )
        + Math.Atan(temperatureC + relativeHumidityPercent)
        - Math.Atan(relativeHumidityPercent - MeteorologyConstants.WetBulbHumidityShift)
        + (
            MeteorologyConstants.WetBulbPowerScale
            * Math.Pow(relativeHumidityPercent, MeteorologyConstants.WetBulbPowerExponent)
            * Math.Atan(MeteorologyConstants.WetBulbHumidityArcTangentScale * relativeHumidityPercent)
        )
        - MeteorologyConstants.WetBulbOffsetCelsius;

    private static double? CalculateHeatIndexC(double temperatureC, double relativeHumidityPercent)
    {
        double temperatureF = ConvertCelsiusToFahrenheit(temperatureC);
        double simpleHeatIndexF =
            0.5
            * (
                temperatureF
                + MeteorologyConstants.HeatIndexSimpleBaseline
                + (
                    (temperatureF - MeteorologyConstants.HeatIndexSimpleTemperatureOffsetF)
                    * MeteorologyConstants.HeatIndexSimpleTemperatureScale
                )
                + (relativeHumidityPercent * MeteorologyConstants.HeatIndexSimpleHumidityScale)
            );
        double averagedSimpleHeatIndexF = (simpleHeatIndexF + temperatureF) / 2.0;

        if (averagedSimpleHeatIndexF < MeteorologyConstants.HeatIndexFullRegressionMinimumF)
        {
            return ConvertFahrenheitToCelsius(averagedSimpleHeatIndexF);
        }

        double heatIndexF =
            MeteorologyConstants.HeatIndexRothfuszCoefficient0
            + (MeteorologyConstants.HeatIndexRothfuszCoefficient1 * temperatureF)
            + (MeteorologyConstants.HeatIndexRothfuszCoefficient2 * relativeHumidityPercent)
            + (MeteorologyConstants.HeatIndexRothfuszCoefficient3 * temperatureF * relativeHumidityPercent)
            + (MeteorologyConstants.HeatIndexRothfuszCoefficient4 * temperatureF * temperatureF)
            + (MeteorologyConstants.HeatIndexRothfuszCoefficient5 * relativeHumidityPercent * relativeHumidityPercent)
            + (
                MeteorologyConstants.HeatIndexRothfuszCoefficient6
                * temperatureF
                * temperatureF
                * relativeHumidityPercent
            )
            + (
                MeteorologyConstants.HeatIndexRothfuszCoefficient7
                * temperatureF
                * relativeHumidityPercent
                * relativeHumidityPercent
            )
            + (
                MeteorologyConstants.HeatIndexRothfuszCoefficient8
                * temperatureF
                * temperatureF
                * relativeHumidityPercent
                * relativeHumidityPercent
            );

        if (
            relativeHumidityPercent < MeteorologyConstants.HeatIndexLowHumidityThresholdPercent
            && temperatureF
                is >= MeteorologyConstants.HeatIndexFullRegressionMinimumF
                    and <= MeteorologyConstants.HeatIndexLowHumidityMaximumF
        )
        {
            double lowHumidityAdjustment =
                (MeteorologyConstants.HeatIndexLowHumidityThresholdPercent - relativeHumidityPercent)
                / 4.0
                * Math.Sqrt(
                    (
                        MeteorologyConstants.HeatIndexAdjustmentLowTemperatureRangeF
                        - Math.Abs(temperatureF - MeteorologyConstants.HeatIndexAdjustmentLowTemperaturePivotF)
                    ) / MeteorologyConstants.HeatIndexAdjustmentLowTemperatureRangeF
                );
            heatIndexF -= lowHumidityAdjustment;
        }
        else if (
            relativeHumidityPercent > MeteorologyConstants.HeatIndexHighHumidityThresholdPercent
            && temperatureF
                is >= MeteorologyConstants.HeatIndexFullRegressionMinimumF
                    and <= MeteorologyConstants.HeatIndexHighHumidityMaximumF
        )
        {
            double highHumidityAdjustment =
                (relativeHumidityPercent - MeteorologyConstants.HeatIndexHighHumidityThresholdPercent)
                / 10.0
                * (MeteorologyConstants.HeatIndexAdjustmentHighTemperaturePivotF - temperatureF)
                / 5.0;
            heatIndexF += highHumidityAdjustment;
        }

        return ConvertFahrenheitToCelsius(heatIndexF);
    }

    private static double CalculateHumidexC(double temperatureC, double dewPointC)
    {
        double dewPointKelvin = dewPointC + MeteorologyConstants.HumidexKelvinOffsetCelsius;
        double humidexVaporPressureHPa =
            MeteorologyConstants.HumidexBaseVaporPressureHPa
            * Math.Exp(
                MeteorologyConstants.HumidexExponentFactorK
                    * ((1.0 / MeteorologyConstants.HumidexKelvinOffsetCelsius) - (1.0 / dewPointKelvin))
            );

        return temperatureC
            + (
                MeteorologyConstants.HumidexCoefficient
                * (humidexVaporPressureHPa - MeteorologyConstants.HumidexBaseline)
            );
    }

    private static double? CalculateBoilingPointC(double? pressureHPa)
    {
        if (pressureHPa is null or <= 0.0)
        {
            return null;
        }

        double logarithmicPressureRatio = Math.Log(pressureHPa.Value / MeteorologyConstants.MagnusBaseVaporPressureHPa);
        double denominator = MeteorologyConstants.MagnusLiquidCoefficientA - logarithmicPressureRatio;
        return Math.Abs(denominator) < double.Epsilon
            ? null
            : (MeteorologyConstants.MagnusLiquidCoefficientB * logarithmicPressureRatio) / denominator;
    }

    private static double CalculateDynamicViscosityForKelvinPaS(double temperatureKelvin) =>
        MeteorologyConstants.SutherlandReferenceDynamicViscosityPaS
        * Math.Pow(temperatureKelvin / MeteorologyConstants.SutherlandReferenceTemperatureK, 1.5)
        * (
            (MeteorologyConstants.SutherlandReferenceTemperatureK + MeteorologyConstants.SutherlandConstantK)
            / (temperatureKelvin + MeteorologyConstants.SutherlandConstantK)
        );

    private static double CalculateThermalConductivityForKelvinWPerMK(double temperatureKelvin) =>
        MeteorologyConstants.ThermalConductivityReferenceWPerMK
        * Math.Pow(
            temperatureKelvin / MeteorologyConstants.ThermalConductivityReferenceTemperatureK,
            MeteorologyConstants.ThermalConductivityTemperatureExponent
        );

    private static double CalculateRadioRefractivityForKelvinN(
        double pressureHPa,
        double actualVaporPressureHPa,
        double temperatureKelvin
    ) =>
        (MeteorologyConstants.RadioRefractivityDryAirCoefficient * pressureHPa / temperatureKelvin)
        + (
            MeteorologyConstants.RadioRefractivityWaterVaporCoefficient
            * actualVaporPressureHPa
            / (temperatureKelvin * temperatureKelvin)
        );

    private static double ConvertCelsiusToFahrenheit(double temperatureC) =>
        (temperatureC * MeteorologyConstants.FahrenheitScale) + MeteorologyConstants.FahrenheitOffset;

    private static double ConvertFahrenheitToCelsius(double temperatureF) =>
        (temperatureF - MeteorologyConstants.FahrenheitOffset) * MeteorologyConstants.CelsiusPerFahrenheitDegree;
}
