using MeteoStation.Meteorology;

namespace MeteoStation.Meteorology.Tests;

public class MeteorologyCalculatorTests
{
    [Test]
    public async Task Calculate_ShouldProduceExpectedDerivedState_WhenReadingIsComplete(
        CancellationToken cancellationToken
    )
    {
        var state = MeteorologyCalculator.Calculate(new MeteorologyInput(25.0, 45.0, 1013.25, 50_000.0));

        await Assert.That(state.DewPointC).IsNotNull();
        await Assert.That(Math.Abs(state.DewPointC!.Value - 12.237651450925766)).IsLessThan(0.000001);
        await Assert.That(state.FrostPointC).IsNull();
        await Assert.That(Math.Abs(state.WetBulbTemperatureC!.Value - 17.208178135531163)).IsLessThan(0.000001);
        await Assert.That(state.SaturationVaporPressureOverIceHPa).IsNull();
        await Assert.That(Math.Abs(state.VaporPressureDeficitHPa!.Value - 17.380313040685834)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.AbsoluteHumidityGM3!.Value - 10.334771992616442)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.MixingRatioGKg!.Value - 8.853497029596285)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.SaturationMixingRatioGKg!.Value - 20.022777971783782)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.SpecificHumidityGKg!.Value - 8.775800505885101)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.DryAirDensityKgM3!.Value - 1.1673095905570883)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.MoistAirDensityKgM3!.Value - 1.1776443625497048)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.VirtualTemperatureC!.Value - 26.59013859410811)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.PotentialTemperatureK!.Value - 297.0322787883007)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(state.VirtualPotentialTemperatureK!.Value - 298.61645618289117))
            .IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(state.EquivalentPotentialTemperatureK!.Value - 323.029882510583))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.WetBulbPotentialTemperatureK!.Value - 289.631636690514)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.SpecificEnthalpyKJKg!.Value - 47.70428368289654)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.SensibleEnthalpyKJKg!.Value - 25.561687611876227)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.LatentEnthalpyKJKg!.Value - 22.14259607102031)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.MoistAirSpecificHeatJPerKgK!.Value - 1013.4945336320259)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(state.MoistAirSpecificGasConstantJPerKgK!.Value - 288.580938398252))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.HeatCapacityRatio!.Value - 1.39809011763007)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.SpeedOfSoundMps!.Value - 346.831720638117)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.DynamicViscosityPaS!.Value - 1.8373249761569e-05)).IsLessThan(1.0e-12);
        await Assert.That(Math.Abs(state.KinematicViscosityM2S!.Value - 1.56016963574548e-05)).IsLessThan(1.0e-12);
        await Assert.That(Math.Abs(state.ThermalConductivityWPerMK!.Value - 0.0260763793587273)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.ThermalDiffusivityM2S!.Value - 2.18480017774318e-05)).IsLessThan(1.0e-12);
        await Assert.That(Math.Abs(state.PrandtlNumber!.Value - 0.714101752480213)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.TotalMolarDensityMolM3!.Value - 40.87404452357612)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.WaterVaporMolarDensityMolM3!.Value - 0.5736386695851019)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.WaterVaporMoleculesPerM3!.Value - 3.4545328136206146e23)).IsLessThan(1.0e17);
        await Assert.That(Math.Abs(state.DryAirMoleFraction!.Value - 0.9859656983723686)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.WaterVaporMoleFraction!.Value - 0.014034301627631383)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.MeanMolarMassGPerMol!.Value - 28.81178187100314)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.OxygenPartialPressureHPa!.Value - 209.29673134198063)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.LiftedCondensationLevelM!.Value - 1595.2935686342794)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.PressureAltitudeM!.Value)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.DensityAltitudeM!.Value - 408.7605773620304)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.RelativeAirDensityPercent!.Value - 96.13423367752691)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.RadioRefractivityN!.Value - 323.388981500017)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.RefractiveIndex!.Value - 1.0003233889815)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.HeatIndexC!.Value - 24.865277777777774)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.HumidexC!.Value - 27.389596836893766)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.ApparentTemperatureC!.Value - 25.6926845209852)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.CloudBaseEstimateM!.Value - 1595.2935686342794)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.HumidifierControlErrorPercent!.Value)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.DehumidifierControlErrorPercent!.Value)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.CondensationRiskPercent!.Value)).IsLessThan(0.000001);
        await Assert.That(state.DewPointComfortClass).IsEqualTo("Comfortable");
        await Assert.That(state.IndoorComfortZone).IsEqualTo("Comfortable");
        await Assert.That(Math.Abs(state.GasScorePercent!.Value - 47.916666666666664)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.EstimatedIaqIndex!.Value - 260.416666666667)).IsLessThan(0.000001);
        await Assert.That(state.AirQualityCategory).IsEqualTo("Very Unhealthy");
        await Assert
            .That(Math.Abs(state.HumidityCompensatedGasScorePercent!.Value - 33.3333333333333))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.GasLoadPercent!.Value - 66.6666666666667)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.EstimatedEco2Ppm!.Value - 1131.40598233886)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.EstimatedBvocPpm!.Value - 2.46531538296192)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.GasConductanceMicroSiemens!.Value - 20.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.GasBaselineRatio!.Value - 0.3333333333333333)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.Log10GasResistance!.Value - 4.698970004336019)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.GasBaselineLog10Delta!.Value - -0.4771212547196626)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.BoilingPointC!.Value - 99.3261916413183)).IsLessThan(0.000001);
    }

    [Test]
    public async Task Calculate_ShouldProduceFrostPoint_WhenVaporPressureCanSaturateOverIce(
        CancellationToken cancellationToken
    )
    {
        var state = MeteorologyCalculator.Calculate(new MeteorologyInput(-5.0, 80.0, 1013.25, null));

        await Assert.That(Math.Abs(state.DewPointC!.Value - -7.91739842697402)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(state.FrostPointC!.Value - -7.01413612913184)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(state.SaturationVaporPressureOverIceHPa!.Value - 4.01737703441042))
            .IsLessThan(0.000001);
    }

    [Test]
    public async Task Calculate_ShouldKeepDerivedAreasIndependent_WhenInputsArePartial(
        CancellationToken cancellationToken
    )
    {
        var state = MeteorologyCalculator.Calculate(new MeteorologyInput(null, null, 1000.0, 200_000.0));

        await Assert.That(state.DewPointC).IsNull();
        await Assert.That(state.AbsoluteHumidityGM3).IsNull();
        await Assert.That(state.PressureAltitudeM).IsNotNull();
        await Assert.That(state.GasConductanceMicroSiemens).IsNotNull();
        await Assert.That(state.GasBaselineRatio).IsNotNull();
        await Assert.That(state.GasScorePercent).IsNull();
        await Assert.That(state.HasPressureState).IsTrue();
        await Assert.That(state.HasGasState).IsTrue();
        await Assert.That(state.HasMoistAirState).IsFalse();
    }

    [Test]
    public async Task CalculateStatistics_ShouldProduceExpectedSummary_ForSimpleSeries(
        CancellationToken cancellationToken
    )
    {
        TimeSeriesStatistics? statistics = MeteorologyTimeSeriesAnalyzer.CalculateStatistics(
            [
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 0.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T01:00:00Z"), 2.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T02:00:00Z"), 4.0),
            ],
            1.0
        );

        await Assert.That(statistics).IsNotNull();
        await Assert.That(statistics!.Value.Count).IsEqualTo(3);
        await Assert.That(Math.Abs(statistics.Value.DurationHours - 2.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Mean - 2.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Median - 2.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Percentile10 - 0.4)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Percentile25 - 1.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Percentile75 - 3.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Percentile90 - 3.6)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Variance - 2.66666666666667)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.StandardDeviation - 1.632993161855452)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.RootMeanSquare - 2.581988897471611)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.SlopePerHour - 2.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.IntegralValueHours - 4.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.ExceedanceHours!.Value - 1.5)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(statistics.Value.Lag1Autocorrelation!.Value - 1.0)).IsLessThan(0.000001);
        await Assert.That(statistics.Value.DecorrelationTimeHours).IsNull();
        await Assert.That(statistics.Value.ChangePointCount).IsEqualTo(0);
    }

    [Test]
    public async Task DetectEvents_ShouldIdentifyHumidityAndGasSignatures_WhenRecentChangesAreLarge(
        CancellationToken cancellationToken
    )
    {
        MeteorologyObservation[] observations =
        [
            CreateObservation("2026-06-14T00:00:00Z", 25.0, 40.0, 1013.2, 100_000.0),
            CreateObservation("2026-06-14T00:10:00Z", 24.5, 55.0, 1012.4, 70_000.0),
            CreateObservation("2026-06-14T00:20:00Z", 24.0, 70.0, 1011.8, 60_000.0),
        ];

        MeteorologyDetectedEvent[] detectedEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents(observations);

        await Assert.That(detectedEvents.Length).IsGreaterThan(0);
        await Assert
            .That(
                detectedEvents.Any(static detectedEvent => detectedEvent.Kind == MeteorologyEventKind.RapidHumidityRise)
            )
            .IsTrue();
        await Assert
            .That(detectedEvents.Any(static detectedEvent => detectedEvent.Kind == MeteorologyEventKind.GasLoadSpike))
            .IsTrue();
        await Assert
            .That(
                detectedEvents.Any(static detectedEvent =>
                    detectedEvent.Kind == MeteorologyEventKind.RapidPressureChange
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task DetectEvents_ShouldIdentifyExpandedHeuristicPatterns_WhenSignaturesMatch(
        CancellationToken cancellationToken
    )
    {
        MeteorologyDetectedEvent[] doorWindowEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents([
            CreateObservation("2026-06-14T00:00:00Z", 22.0, 40.0, 1013.5, 100_000.0),
            CreateObservation("2026-06-14T00:20:00Z", 19.8, 55.0, 1011.4, 100_000.0),
        ]);
        MeteorologyDetectedEvent[] hvacEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents([
            CreateObservation("2026-06-14T00:00:00Z", 22.0, 40.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:10:00Z", 22.6, 43.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:20:00Z", 22.0, 40.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:30:00Z", 22.6, 43.0, 1013.0, 100_000.0),
        ]);
        MeteorologyDetectedEvent[] humidifierEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents([
            CreateObservation("2026-06-14T00:00:00Z", 23.0, 40.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:20:00Z", 23.6, 72.0, 1013.0, 100_000.0),
        ]);
        MeteorologyDetectedEvent[] dehumidifierEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents([
            CreateObservation("2026-06-14T00:00:00Z", 25.0, 72.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:20:00Z", 23.8, 42.0, 1013.0, 100_000.0),
        ]);
        MeteorologyDetectedEvent[] rainEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents([
            CreateObservation("2026-06-14T00:00:00Z", 20.0, 70.0, 1014.0, 100_000.0),
            CreateObservation("2026-06-14T03:00:00Z", 19.0, 98.0, 1011.5, 100_000.0),
        ]);
        MeteorologyDetectedEvent[] enclosureEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents([
            CreateObservation("2026-06-14T00:00:00Z", 22.0, 40.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:10:00Z", 22.0, 48.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:20:00Z", 22.0, 52.0, 1013.0, 100_000.0),
            CreateObservation("2026-06-14T00:30:00Z", 22.0, 56.0, 1013.0, 100_000.0),
        ]);

        await Assert
            .That(
                doorWindowEvents.Any(static detectedEvent =>
                    detectedEvent.Kind == MeteorologyEventKind.DoorOrWindowOpening
                )
            )
            .IsTrue();
        await Assert
            .That(hvacEvents.Any(static detectedEvent => detectedEvent.Kind == MeteorologyEventKind.HvacCycleSignal))
            .IsTrue();
        await Assert
            .That(
                humidifierEvents.Any(static detectedEvent =>
                    detectedEvent.Kind == MeteorologyEventKind.ShowerOrHumidifierSignal
                )
            )
            .IsTrue();
        await Assert
            .That(
                dehumidifierEvents.Any(static detectedEvent =>
                    detectedEvent.Kind == MeteorologyEventKind.DehumidifierOrAcSignal
                )
            )
            .IsTrue();
        await Assert
            .That(rainEvents.Any(static detectedEvent => detectedEvent.Kind == MeteorologyEventKind.RainNearbySignal))
            .IsTrue();
        await Assert
            .That(
                enclosureEvents.Any(static detectedEvent =>
                    detectedEvent.Kind == MeteorologyEventKind.SensorEnclosureIssue
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task HelperCalculations_ShouldProduceExpectedDerivedValues_ForKnownInputs(
        CancellationToken cancellationToken
    )
    {
        double relativeHumidityAt18C = MeteorologyCalculator.CalculateRelativeHumidityAtTemperaturePercent(
            14.220256124197355,
            18.0
        );
        double equivalentPotentialTemperatureK = MeteorologyCalculator.CalculateEquivalentPotentialTemperatureK(
            25.0,
            1013.25,
            12.237651450925766,
            8.853497029596285
        );
        double? wetBulbPotentialTemperatureK = MeteorologyCalculator.CalculateWetBulbPotentialTemperatureK(
            323.029882510583
        );
        double apparentTemperatureC = MeteorologyCalculator.CalculateApparentTemperatureC(25.0, 14.220256124197355);
        double dynamicViscosityPaS = MeteorologyCalculator.CalculateDynamicViscosityPaS(25.0);
        double thermalConductivityWPerMK = MeteorologyCalculator.CalculateThermalConductivityWPerMK(25.0);
        double radioRefractivityN = MeteorologyCalculator.CalculateRadioRefractivityN(
            1013.25,
            14.220256124197355,
            25.0
        );
        double staticPressureForceN = MeteorologyCalculator.CalculateStaticPressureForceN(1013.25, 0.1);
        double buoyantForceN = MeteorologyCalculator.CalculateBuoyantForceN(1.1776443625497048, 0.5);
        double humidifierControlErrorPercent = MeteorologyCalculator.CalculateHumidifierControlErrorPercent(38.0);
        double dehumidifierControlErrorPercent = MeteorologyCalculator.CalculateDehumidifierControlErrorPercent(52.0);
        double cloudBaseEstimateM = MeteorologyCalculator.CalculateApproximateCloudBaseM(25.0, 12.237651450925766);
        double condensationRiskPercent = MeteorologyCalculator.CalculateCondensationRiskPercent(23.0, 24.0);
        string pressureTendency = MeteorologyCalculator.ClassifyPressureTendency(-2.0);
        double pressureAnomalyHPa = MeteorologyCalculator.CalculatePressureAnomalyHPa(1009.0, 1013.0);
        string weatherNowcast = MeteorologyCalculator.ClassifyShortRangeWeatherNowcast(-0.5, -4.0, 80.0);
        double ventilationAirChangesPerHour = MeteorologyCalculator.CalculateVentilationAirChangesPerHour(1.25);
        double ventilationAirflowM3PerHour = MeteorologyCalculator.CalculateVentilationAirflowM3PerHour(40.0, 1.25);
        double reynoldsNumber = MeteorologyCalculator.CalculateReynoldsNumber(
            1.1776443625497048,
            1.5,
            0.25,
            1.8373249761569e-05
        );

        await Assert.That(Math.Abs(relativeHumidityAt18C - 69.059579241741)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(equivalentPotentialTemperatureK - 323.029882510583)).IsLessThan(0.000001);
        await Assert.That(wetBulbPotentialTemperatureK).IsNotNull();
        await Assert.That(Math.Abs(wetBulbPotentialTemperatureK!.Value - 289.631636690514)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(apparentTemperatureC - 25.6926845209851)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(dynamicViscosityPaS - 1.8373249761569e-05)).IsLessThan(1.0e-12);
        await Assert.That(Math.Abs(thermalConductivityWPerMK - 0.0260763793587273)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(radioRefractivityN - 323.388981500016)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(staticPressureForceN - 10132.5)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(buoyantForceN - 5.77437304399903)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(humidifierControlErrorPercent - 7.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(dehumidifierControlErrorPercent - 7.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(cloudBaseEstimateM - 1595.2935686342794)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(condensationRiskPercent - 100.0)).IsLessThan(0.000001);
        await Assert.That(MeteorologyCalculator.ClassifyAirQualityCategory(45.0)).IsEqualTo("Excellent");
        await Assert.That(MeteorologyCalculator.ClassifyDewPointComfort(12.0)).IsEqualTo("Comfortable");
        await Assert.That(MeteorologyCalculator.ClassifyIndoorComfortZone(22.0, 45.0)).IsEqualTo("Comfortable");
        await Assert.That(pressureTendency).IsEqualTo("Falling Fast");
        await Assert.That(Math.Abs(pressureAnomalyHPa + 4.0)).IsLessThan(0.000001);
        await Assert.That(weatherNowcast).IsEqualTo("Deteriorating / Rain Risk");
        await Assert.That(Math.Abs(ventilationAirChangesPerHour - 1.25)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(ventilationAirflowM3PerHour - 50.0)).IsLessThan(0.000001);
        await Assert.That(MeteorologyCalculator.IsCondensationRisk(20.0, 20.0)).IsTrue();
        await Assert.That(Math.Abs(reynoldsNumber - 24035.8478596346)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(MeteorologyCalculator.CalculateEstimatedIaqIndex(47.916666666666664) - 260.416666666667))
            .IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(MeteorologyCalculator.CalculateEstimatedEco2Ppm(260.416666666667) - 1131.40598233886))
            .IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(MeteorologyCalculator.CalculateEstimatedBvocPpm(260.416666666667) - 2.46531538296192))
            .IsLessThan(0.000001);
    }

    [Test]
    public async Task AnalyticsHelpers_ShouldProduceExpectedSeriesAndCorrelations_ForKnownInputs(
        CancellationToken cancellationToken
    )
    {
        TimeSeriesPoint[] baseSeries =
        [
            new(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 0.0),
            new(DateTimeOffset.Parse("2026-06-14T01:00:00Z"), 2.0),
            new(DateTimeOffset.Parse("2026-06-14T02:00:00Z"), 4.0),
        ];
        TimeSeriesPoint[] rollingAverage = MeteorologyTimeSeriesAnalyzer.CalculateRollingAverage(baseSeries, 2);
        TimeSeriesPoint[] exponentialMovingAverage = MeteorologyTimeSeriesAnalyzer.CalculateExponentialMovingAverage(
            baseSeries,
            0.5
        );
        TimeSeriesCorrelation? correlation = MeteorologyTimeSeriesAnalyzer.CalculateCorrelation(
            [
                new(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 0.0),
                new(DateTimeOffset.Parse("2026-06-14T01:00:00Z"), 1.0),
                new(DateTimeOffset.Parse("2026-06-14T02:00:00Z"), 2.0),
                new(DateTimeOffset.Parse("2026-06-14T03:00:00Z"), 3.0),
            ],
            [
                new(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 10.0),
                new(DateTimeOffset.Parse("2026-06-14T01:00:00Z"), 0.0),
                new(DateTimeOffset.Parse("2026-06-14T02:00:00Z"), 1.0),
                new(DateTimeOffset.Parse("2026-06-14T03:00:00Z"), 2.0),
            ]
        );
        TimeSeriesChangePoint[] changePoints = MeteorologyTimeSeriesAnalyzer.DetectChangePoints(
            [
                new(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 0.0),
                new(DateTimeOffset.Parse("2026-06-14T01:00:00Z"), 0.0),
                new(DateTimeOffset.Parse("2026-06-14T02:00:00Z"), 20.0),
                new(DateTimeOffset.Parse("2026-06-14T03:00:00Z"), 20.0),
            ],
            1.0
        );

        await Assert.That(rollingAverage.Length).IsEqualTo(3);
        await Assert.That(Math.Abs(rollingAverage[0].Value - 0.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(rollingAverage[1].Value - 1.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(rollingAverage[2].Value - 3.0)).IsLessThan(0.000001);
        await Assert.That(exponentialMovingAverage.Length).IsEqualTo(3);
        await Assert.That(Math.Abs(exponentialMovingAverage[0].Value - 0.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(exponentialMovingAverage[1].Value - 1.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(exponentialMovingAverage[2].Value - 2.5)).IsLessThan(0.000001);
        await Assert.That(correlation).IsNotNull();
        await Assert.That(Math.Abs(correlation!.Value.PearsonCorrelation - -0.649241052478282)).IsLessThan(0.000001);
        await Assert.That(correlation.Value.BestLagSteps).IsEqualTo(1);
        await Assert.That(Math.Abs(correlation.Value.BestLagHours!.Value - 1.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(correlation.Value.BestLagCorrelation - 1.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(correlation.Value.HysteresisArea!.Value - 11.0)).IsLessThan(0.000001);
        await Assert.That(changePoints.Length).IsEqualTo(1);
        await Assert.That(Math.Abs(changePoints[0].Delta - 20.0)).IsLessThan(0.000001);
    }

    [Test]
    public async Task AdvancedAssessments_ShouldProduceExpectedAirQualityAndSignalSummaries_ForKnownInputs(
        CancellationToken cancellationToken
    )
    {
        MeteorologyObservation[] observations =
        [
            CreateObservation("2026-06-14T00:00:00Z", 24.0, 42.0, 1013.5, 120_000.0),
            CreateObservation("2026-06-14T00:15:00Z", 24.4, 48.0, 1013.0, 90_000.0),
            CreateObservation("2026-06-14T00:30:00Z", 25.0, 55.0, 1012.6, 70_000.0),
            CreateObservation("2026-06-14T00:45:00Z", 25.3, 58.0, 1012.2, 65_000.0),
        ];
        MeteorologyAirQualityAssessment assessment = MeteorologyTimeSeriesAnalyzer.AssessAirQuality(observations);
        TimeSeriesSignalAnalysis? signalAnalysis = MeteorologyTimeSeriesAnalyzer.AnalyzeSignal([
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 0.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T06:00:00Z"), 1.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T12:00:00Z"), 0.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T18:00:00Z"), -1.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-15T00:00:00Z"), 0.0),
        ]);
        SpectralComponent[] powerSpectralDensity = MeteorologyTimeSeriesAnalyzer.CalculatePowerSpectralDensity([
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 0.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T06:00:00Z"), 1.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T12:00:00Z"), 0.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T18:00:00Z"), -1.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-15T00:00:00Z"), 0.0),
        ]);
        AllanDeviationPoint[] allanDeviationProfile = MeteorologyTimeSeriesAnalyzer.CalculateAllanDeviationProfile([
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 0.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T06:00:00Z"), 1.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T12:00:00Z"), 0.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T18:00:00Z"), -1.0),
            new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-15T00:00:00Z"), 0.0),
        ]);
        TimeSeriesPoint[] rollingMinimum = MeteorologyTimeSeriesAnalyzer.CalculateRollingMinimum(
            [
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 5.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T01:00:00Z"), 3.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T02:00:00Z"), 4.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T03:00:00Z"), 2.0),
            ],
            2
        );
        TimeSeriesPoint[] rollingMaximum = MeteorologyTimeSeriesAnalyzer.CalculateRollingMaximum(
            [
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T00:00:00Z"), 5.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T01:00:00Z"), 3.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T02:00:00Z"), 4.0),
                new TimeSeriesPoint(DateTimeOffset.Parse("2026-06-14T03:00:00Z"), 2.0),
            ],
            2
        );
        MeteorologyDetectedEvent[] detectedEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents(observations);

        await Assert.That(Math.Abs(assessment.LatestEstimatedIaqIndex!.Value - 250.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.StaticIaqIndex!.Value - 148.866666666667)).IsLessThan(0.000001);
        await Assert.That(assessment.IaqAccuracyLevel).IsEqualTo(1);
        await Assert.That(Math.Abs(assessment.LatestEstimatedEco2Ppm!.Value - 1096.4404506369)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.LatestEstimatedBvocPpm!.Value - 2.3592566540536)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(assessment.HumidityCompensatedGasScorePercent!.Value - 43.3333333333333))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.LongTermGasBaselineOhms!.Value - 111000.0)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(assessment.DriftCompensatedGasScorePercent!.Value - 58.5585585585586))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.GasStabilizationPercent!.Value - 32.4042792792793)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.PeakGasLoadPercent!.Value - 56.6666666666667)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.RollingMinimumGasResistanceOhms!.Value - 65000.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.RollingMaximumGasResistanceOhms!.Value - 90000.0)).IsLessThan(0.000001);
        await Assert.That(assessment.GasRecoveryTimeMinutes).IsNull();
        await Assert.That(Math.Abs(assessment.VocExposurePercentHours!.Value - 32.9166666666667)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.GasEventFrequencyPerHour!.Value - 1.33333333333333)).IsLessThan(0.000001);
        await Assert.That(assessment.MeanEventRecurrenceHours).IsNull();
        await Assert.That(assessment.VentilationDecayRatePerHour).IsNull();
        await Assert.That(Math.Abs(assessment.OccupancyLikelihoodPercent!.Value - 100.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.VentilationEffectivenessPercent!.Value - 0.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.StormShiftProbabilityPercent!.Value - 80.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.FloorChangeLikelihoodPercent!.Value - 100.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.SensorFoulingRiskPercent!.Value - 0.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.EnclosureAirflowQualityPercent!.Value - 100.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.MoldRiskPercent!.Value - 0.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(assessment.HeatStressRiskPercent!.Value - 24.6886516398479)).IsLessThan(0.000001);

        await Assert.That(signalAnalysis).IsNotNull();
        await Assert.That(signalAnalysis!.Value.SampleCount).IsEqualTo(5);
        await Assert
            .That(Math.Abs(signalAnalysis.Value.DominantFrequencyPerHour!.Value - 0.0333333333333333))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(signalAnalysis.Value.DominantPeriodHours!.Value - 30.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(signalAnalysis.Value.DominantPower!.Value - 0.723606797749979)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(signalAnalysis.Value.AllanDeviation!.Value - 0.707106781186548))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(signalAnalysis.Value.DiurnalAmplitude!.Value - 0.8)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(signalAnalysis.Value.DiurnalPhaseHourUtc!.Value - 6.0)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(signalAnalysis.Value.BaselineDriftPerHour!.Value - -0.0333333333333333))
            .IsLessThan(0.000001);
        await Assert.That(Math.Abs(signalAnalysis.Value.LatestAnomalyScore!.Value)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(signalAnalysis.Value.HighFrequencyFluctuationRms!.Value - 1.0)).IsLessThan(0.000001);

        await Assert.That(powerSpectralDensity.Length).IsEqualTo(2);
        await Assert.That(Math.Abs(powerSpectralDensity[0].FrequencyPerHour - 0.0333333333333333)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(powerSpectralDensity[0].PeriodHours - 30.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(powerSpectralDensity[0].Power - 0.723606797749979)).IsLessThan(0.000001);
        await Assert.That(allanDeviationProfile.Length).IsEqualTo(2);
        await Assert.That(Math.Abs(allanDeviationProfile[0].AveragingTimeHours - 6.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(allanDeviationProfile[0].AllanDeviation - 0.707106781186548)).IsLessThan(0.000001);
        await Assert.That(rollingMinimum.Length).IsEqualTo(4);
        await Assert.That(Math.Abs(rollingMinimum[2].Value - 3.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(rollingMinimum[3].Value - 2.0)).IsLessThan(0.000001);
        await Assert.That(rollingMaximum.Length).IsEqualTo(4);
        await Assert.That(Math.Abs(rollingMaximum[1].Value - 5.0)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(rollingMaximum[3].Value - 4.0)).IsLessThan(0.000001);
        await Assert
            .That(
                detectedEvents.Any(static detectedEvent =>
                    detectedEvent.Kind == MeteorologyEventKind.HumanPresenceSignal
                )
            )
            .IsTrue();
        await Assert
            .That(
                detectedEvents.Any(static detectedEvent =>
                    detectedEvent.Kind == MeteorologyEventKind.CookingOrCleaningSignal
                )
            )
            .IsTrue();
    }

    private static MeteorologyObservation CreateObservation(
        string observedAtUtc,
        double temperatureC,
        double relativeHumidityPercent,
        double pressureHPa,
        double gasResistanceOhms
    )
    {
        var meteorology = MeteorologyCalculator.Calculate(
            new MeteorologyInput(temperatureC, relativeHumidityPercent, pressureHPa, gasResistanceOhms)
        );

        return new MeteorologyObservation(
            DateTimeOffset.Parse(observedAtUtc),
            temperatureC,
            relativeHumidityPercent,
            pressureHPa,
            gasResistanceOhms,
            meteorology
        );
    }
}
