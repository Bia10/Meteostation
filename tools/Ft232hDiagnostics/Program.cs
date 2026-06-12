using System.Device.I2c;
using Iot.Device.Ft232H;
using Iot.Device.FtCommon;

Console.WriteLine("FT232H wired meteostation diagnostics");
Console.WriteLine();

var devices = FtCommon.GetDevices();

if (devices.Count == 0)
{
    Console.WriteLine("FAIL: No FTDI/FT232H device found.");
    Console.WriteLine("Check USB cable and FTDI D2XX driver.");
    return 1;
}

Console.WriteLine($"Found {devices.Count} FTDI device(s).");
Console.WriteLine();

for (int i = 0; i < devices.Count; i++)
{
    var d = devices[i];
    Console.WriteLine($"[{i}] Description : {d.Description}");
    Console.WriteLine($"    Serial      : {d.SerialNumber}");
    Console.WriteLine($"    Type        : {d.Type}");
    Console.WriteLine($"    Flags       : {d.Flags}");
    Console.WriteLine();
}

using var ft232h = new Ft232HDevice(devices[0]);
ft232h.I2cBusFrequencyKbps = 100;

Console.WriteLine("Logical FT232H pin map used by .NET:");
foreach (
    var name in new[] { "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7", "C0", "C1", "C2", "C3", "C4", "C5", "C6", "C7" }
)
{
    Console.WriteLine($"  {name, -2} -> pin number {Ft232HDevice.GetPinNumberFromString(name)}");
}

Console.WriteLine();
Console.WriteLine("Expected final wiring:");
Console.WriteLine("  D0       -> BME680 SCL");
Console.WriteLine("  D1 or D2 -> BME680 SDA   // I2C switch must be ON");
Console.WriteLine("  3V       -> BME680 VCC");
Console.WriteLine("  GND      -> BME680 GND");
Console.WriteLine("  GND      -> BME680 SDO   // 0x76");
Console.WriteLine("  3V       -> BME680 CS    // final design; C7 variant removed");
Console.WriteLine();

Console.WriteLine("BME680 chip-id test:");
TestBme680Address(ft232h, 0x76);
TestBme680Address(ft232h, 0x77);

return 0;

static void TestBme680Address(Ft232HDevice ft232h, byte address)
{
    try
    {
        using I2cDevice device = ft232h.CreateI2cDevice(new I2cConnectionSettings(0, address));
        Span<byte> register = stackalloc byte[] { 0xD0 };
        Span<byte> response = stackalloc byte[1];
        device.WriteRead(register, response);
        string status = response[0] == 0x61 ? "OK" : "UNEXPECTED";
        Console.WriteLine($"  0x{address:X2}: replied chip-id 0x{response[0]:X2} [{status}]");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  0x{address:X2}: no reply ({ex.GetType().Name})");
    }
}
