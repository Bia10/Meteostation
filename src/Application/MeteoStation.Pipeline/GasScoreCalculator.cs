using System;

namespace MeteoStation.Pipeline;

public static class GasScoreCalculator
{
    private const double IdealHumidityPercent = 40.0;
    private const double HumidityWeight = 0.25;
    private const double GasWeight = 0.75;
    private const double DefaultGasBaselineOhms = 150000.0; // Typical clean air gas resistance for BME680

    public static double CalculatePercent(
        double gasResistanceOhms,
        double humidityPercent,
        double gasBaselineOhms = DefaultGasBaselineOhms
    )
    {
        if (gasResistanceOhms <= 0 || gasBaselineOhms <= 0)
        {
            return 0.0;
        }

        // Clamp humidity input
        double rh = Math.Clamp(humidityPercent, 0.0, 100.0);

        // Humidity score (ideal is 40%, deviations reduce score)
        double humidityOffset = rh - IdealHumidityPercent;
        double humidityScore;
        if (humidityOffset > 0)
        {
            humidityScore = (100.0 - IdealHumidityPercent - humidityOffset) / (100.0 - IdealHumidityPercent);
        }
        else
        {
            humidityScore = (IdealHumidityPercent + humidityOffset) / IdealHumidityPercent;
        }
        humidityScore = Math.Clamp(humidityScore, 0.0, 1.0) * HumidityWeight * 100.0;

        // Gas score (ratio of gas resistance to baseline, capped at 1.0)
        // Lower resistance means more VOCs, resulting in a lower score.
        double gasRatio = gasResistanceOhms / gasBaselineOhms;
        double gasScore = Math.Clamp(gasRatio, 0.0, 1.0) * GasWeight * 100.0;

        return Math.Clamp(humidityScore + gasScore, 0.0, 100.0);
    }
}
