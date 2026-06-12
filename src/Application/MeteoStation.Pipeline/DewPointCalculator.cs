namespace MeteoStation.Pipeline;

public static class DewPointCalculator
{
    public static double CalculateC(double temperatureC, double humidityPercent)
    {
        double rh = Math.Clamp(humidityPercent, 0.0001, 100.0);

        const double magnusCoefficientA = 17.62;
        const double magnusCoefficientB = 243.12;

        double tempDenom = magnusCoefficientB + temperatureC;
        if (Math.Abs(tempDenom) < 1e-9)
        {
            return double.NaN;
        }

        double gamma = Math.Log(rh / 100.0) + (magnusCoefficientA * temperatureC) / tempDenom;

        double gammaDenom = magnusCoefficientA - gamma;
        if (Math.Abs(gammaDenom) < 1e-9)
        {
            return double.NaN;
        }

        return (magnusCoefficientB * gamma) / gammaDenom;
    }
}
