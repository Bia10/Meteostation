namespace MeteoStation.Pipeline;

public static class AbsoluteHumidityCalculator
{
    public static double CalculateGM3(double temperatureC, double humidityPercent)
    {
        double rh = Math.Clamp(humidityPercent, 0.0, 100.0);

        const double saturationVaporPressureAtZeroC = 6.112;
        const double magnusCoefficientA = 17.67;
        const double magnusCoefficientB = 243.5;
        const double absoluteHumidityConversionFactor = 216.7;
        const double kelvinOffsetC = 273.15;

        double tempDenom1 = temperatureC + magnusCoefficientB;
        if (Math.Abs(tempDenom1) < 1e-9)
        {
            return 0;
        }

        double saturationHpa =
            saturationVaporPressureAtZeroC * Math.Exp((magnusCoefficientA * temperatureC) / tempDenom1);
        double vaporPressureHpa = saturationHpa * rh / 100.0;

        double tempK = temperatureC + kelvinOffsetC;
        if (tempK <= 1e-9)
        {
            return 0;
        }

        return absoluteHumidityConversionFactor * vaporPressureHpa / tempK;
    }
}
