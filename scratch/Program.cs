using System;
using MeteoStation.Pipeline;

Console.WriteLine("=== Testing DewPointCalculator (with properly named constants) ===");
Console.WriteLine($"Normal (20C, 50%): {DewPointCalculator.CalculateC(20.0, 50.0):F4} °C");
Console.WriteLine($"100% Humidity (20C, 100%): {DewPointCalculator.CalculateC(20.0, 100.0):F4} °C");
Console.WriteLine($"Over-saturated (20C, 105%): {DewPointCalculator.CalculateC(20.0, 105.0):F4} °C");
Console.WriteLine($"Zero Humidity (20C, 0%): {DewPointCalculator.CalculateC(20.0, 0.0):F4} °C");
Console.WriteLine($"Negative Humidity (20C, -10%): {DewPointCalculator.CalculateC(20.0, -10.0):F4} °C");
Console.WriteLine($"Extreme Low Temp (-243.12C, 50%): {DewPointCalculator.CalculateC(-243.12, 50.0)}");

Console.WriteLine("\n=== Testing AbsoluteHumidityCalculator (with properly named constants) ===");
Console.WriteLine($"Normal (20C, 50%): {AbsoluteHumidityCalculator.CalculateGM3(20.0, 50.0):F4} g/m³");
Console.WriteLine($"100% Humidity (20C, 100%): {AbsoluteHumidityCalculator.CalculateGM3(20.0, 100.0):F4} g/m³");
Console.WriteLine($"Over-saturated (20C, 105%): {AbsoluteHumidityCalculator.CalculateGM3(20.0, 105.0):F4} g/m³");
Console.WriteLine($"Zero Humidity (20C, 0%): {AbsoluteHumidityCalculator.CalculateGM3(20.0, 0.0):F4} g/m³");
Console.WriteLine($"Negative Humidity (20C, -10%): {AbsoluteHumidityCalculator.CalculateGM3(20.0, -10.0):F4} g/m³");
Console.WriteLine($"Below Absolute Zero (-280C, 50%): {AbsoluteHumidityCalculator.CalculateGM3(-280.0, 50.0):F4} g/m³");
Console.WriteLine(
    $"Division by Zero Temp (-243.5C, 50%): {AbsoluteHumidityCalculator.CalculateGM3(-243.5, 50.0):F4} g/m³"
);

Console.WriteLine("\n=== Testing GasScoreCalculator ===");
Console.WriteLine(
    $"Clean Air Ideal Humidity (150k Ohm, 40%): {GasScoreCalculator.CalculatePercent(150000.0, 40.0):F2} %"
);
Console.WriteLine(
    $"Clean Air Low Humidity (150k Ohm, 10%): {GasScoreCalculator.CalculatePercent(150000.0, 10.0):F2} %"
);
Console.WriteLine(
    $"Clean Air High Humidity (150k Ohm, 80%): {GasScoreCalculator.CalculatePercent(150000.0, 80.0):F2} %"
);
Console.WriteLine(
    $"Clean Air extreme Humidity (150k Ohm, 105%): {GasScoreCalculator.CalculatePercent(150000.0, 105.0):F2} %"
);
Console.WriteLine($"Poor Air Ideal Humidity (30k Ohm, 40%): {GasScoreCalculator.CalculatePercent(30000.0, 40.0):F2} %");
Console.WriteLine($"Poor Air High Humidity (30k Ohm, 80%): {GasScoreCalculator.CalculatePercent(30000.0, 80.0):F2} %");
Console.WriteLine($"Zero/Negative Gas (0 Ohm, 40%): {GasScoreCalculator.CalculatePercent(0.0, 40.0):F2} %");
