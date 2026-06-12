# Wired Meteostation Manual — RazorSlices Integration

**Project:** Wired BME680 / FT232H Meteostation  
**Runtime:** .NET 10 / C# 14  
**UI:** RazorSlices, HTML5, CSS3, no JavaScript  
**Deployment targets:** Windows, Linux x64, Linux ARM32, Linux ARM64, Raspberry Pi 3-class hosts  
**Architecture:** local-first, wired, no MQTT, no cloud, no Wi-Fi, no MCU firmware

---

## 1. Decision

Use **RazorSlices** as the primary server-rendered UI technology.

RazorSlices replaces the earlier split between:

```text
Razor Pages for normal mode
Minimal API hand-written HTML for Native AOT mode
```

with one consistent UI model:

```text
ASP.NET Core Minimal APIs
RazorSlices .cshtml templates
HTML5 + CSS3
No JavaScript
Native AOT-compatible deployment path
```

This is a better fit for the project than Razor Pages because RazorSlices provides Razor syntax without MVC, Razor Pages, or Blazor, and it is designed for trimming and Native AOT when used with Minimal APIs.

---

## 2. Updated application architecture

```text
┌──────────────────────────────────────────────────────────────┐
│ MeteoStation.Host                                            │
│                                                              │
│  Minimal APIs                                                │
│    ├── HTML endpoints returning RazorSlices                  │
│    ├── SVG chart endpoints returning server-rendered SVG     │
│    ├── JSON API endpoints for diagnostics/export             │
│    └── health endpoints                                      │
│                                                              │
│  RazorSlices UI                                              │
│    ├── Dashboard.cshtml                                      │
│    ├── Stations.cshtml                                       │
│    ├── StationDetail.cshtml                                  │
│    ├── History.cshtml                                        │
│    ├── Alerts.cshtml                                         │
│    ├── Status.cshtml                                         │
│    └── Shared layout/partials                                │
│                                                              │
│  AdapterFleetService                                         │
│    ├── enumerates FT232H adapters                            │
│    ├── matches by FTDI serial number                         │
│    └── starts AdapterWorker per FT232H                       │
│                                                              │
│  AdapterWorker                                               │
│    ├── owns one FT232H / one I²C bus                         │
│    ├── reads 0x76 and/or 0x77 sequentially                   │
│    └── feeds TelemetryPipeline                               │
│                                                              │
│  TelemetryPipeline                                           │
│    ├── validate                                              │
│    ├── normalize                                             │
│    ├── enrich                                                │
│    ├── store                                                 │
│    └── evaluate rules                                        │
│                                                              │
│  Storage                                                     │
│    ├── SQLite direct SQL                                     │
│    └── JSONL fallback                                        │
│                                                              │
└──────────────────────────────────────────────────────────────┘
```

---

## 3. Supported scale range

The app must operate correctly in all supported hardware topologies.

### 3.1 Minimal topology

```text
Host
  └── FT232H serial FT1LWXOI
        └── BME680 at 0x76
```

### 3.2 Dual-sensor topology

```text
Host
  └── FT232H serial FT1LWXOI
        ├── BME680 at 0x76
        └── BME680 at 0x77
```

### 3.3 Maximum planned topology

```text
Host / Raspberry Pi 3
  └── USB hub
        ├── FT232H #1 -> BME680 0x76 + BME680 0x77
        ├── FT232H #2 -> BME680 0x76 + BME680 0x77
        ├── FT232H #3 -> BME680 0x76 + BME680 0x77
        ├── FT232H #4 -> BME680 0x76 + BME680 0x77
        └── FT232H #5 -> BME680 0x76 + BME680 0x77
```

Maximum supported envelope without extra I²C hardware:

```text
5 FT232H adapters × 2 BME680 addresses = 10 BME680 endpoints
```

Rules:

```text
same FT232H bus -> sequential reads
different FT232H adapters -> concurrent workers with global throttling
adapter identity -> FTDI serial number
sensor identity -> adapter serial + I²C address + configured station ID
```

---

## 4. Wiring rules

### 4.1 One BME680 per FT232H

```text
FT232H 3V       -> BME680 VCC
FT232H GND      -> BME680 GND
FT232H D0/SCL   -> BME680 SCL
FT232H D1/D2    -> BME680 SDA
FT232H GND      -> BME680 SDO      // address 0x76
FT232H 3V       -> BME680 CS       // permanent I²C mode
```

### 4.2 Two BME680 on one FT232H

```text
FT232H 3V       -> both BME680 VCC
FT232H GND      -> both BME680 GND
FT232H D0/SCL   -> both BME680 SCL
FT232H D1/D2    -> both BME680 SDA
FT232H 3V       -> both BME680 CS

FT232H GND      -> BME680-A SDO    // 0x76
FT232H 3V       -> BME680-B SDO    // 0x77
```

---

## 5. NuGet packages

```bash
dotnet add src/MeteoStation.Host package RazorSlices
dotnet add src/MeteoStation.Host package System.Device.Gpio
dotnet add src/MeteoStation.Host package Iot.Device.Bindings
dotnet add src/MeteoStation.Host package UnitsNet
dotnet add src/MeteoStation.Host package Microsoft.Data.Sqlite
```

Do not add MVC/Razor Pages packages for the Native AOT host.

---

## 6. Project file

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>14.0</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>

    <IsAotCompatible>true</IsAotCompatible>
    <EnableTrimAnalyzer>true</EnableTrimAnalyzer>
    <EnableAotAnalyzer>true</EnableAotAnalyzer>

    <InvariantGlobalization>true</InvariantGlobalization>

    <!-- Keep slice discovery explicit and predictable. -->
    <EnableDefaultRazorSlices>false</EnableDefaultRazorSlices>
    <RazorSliceProxiesAsRecords>true</RazorSliceProxiesAsRecords>
  </PropertyGroup>

  <ItemGroup>
    <RazorSlice Include="Slices\**\*.cshtml"
                Exclude="Slices\**\_ViewImports.cshtml" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="RazorSlices" Version="0.10.1" />
    <PackageReference Include="System.Device.Gpio" Version="3.*" />
    <PackageReference Include="Iot.Device.Bindings" Version="3.*" />
    <PackageReference Include="UnitsNet" Version="5.*" />
    <PackageReference Include="Microsoft.Data.Sqlite" Version="10.*" />
  </ItemGroup>

</Project>
```

---

## 7. Slice directory layout

```text
MeteoStation.Host/
  Program.cs

  Slices/
    _ViewImports.cshtml

    Layout.cshtml

    Dashboard.cshtml
    Stations.cshtml
    StationDetail.cshtml
    History.cshtml
    Alerts.cshtml
    Status.cshtml

    Partials/
      StationCard.cshtml
      AlertTable.cshtml
      ReadingTable.cshtml
      AdapterStatusTable.cshtml

  wwwroot/
    site.css
```

---

## 8. `_ViewImports.cshtml`

```cshtml
@inherits RazorSlice

@using System.Globalization
@using Microsoft.AspNetCore.Razor
@using Microsoft.AspNetCore.Http.HttpResults
@using RazorSlices
@using MeteoStation.Host.Slices
@using MeteoStation.UiModels

@tagHelperPrefix __disable_tagHelpers__:
@removeTagHelper *, Microsoft.AspNetCore.Mvc.Razor
```

Notes:

```text
Use @inherits RazorSlice<TModel>, not @model.
Do not use MVC Tag Helpers.
Do not use View Components.
Do not use the @section directive.
Use RazorSlices layout/section APIs instead.
```

---

## 9. UI models

Use `readonly record struct` for small hot/transport values and sealed records for larger page models.

```csharp
public readonly record struct StationLatestView(
    string StationId,
    string Location,
    string AdapterSerial,
    byte I2cAddress,
    DateTimeOffset ObservedAtUtc,
    double TemperatureC,
    double HumidityPercent,
    double PressureHPa,
    double GasResistanceOhms,
    ReadingFieldFlags Fields,
    ReadingQuality Quality,
    bool IsWarmup);

public sealed record DashboardView(
    DateTimeOffset GeneratedAtUtc,
    int AdapterCount,
    int ConfiguredSensorCount,
    int HealthySensorCount,
    StationLatestView[] Stations,
    AlertView[] ActiveAlerts);
```

---

## 10. Layout slice

`Slices/Layout.cshtml`

```cshtml
@inherits RazorLayoutSlice<LayoutView>
<!doctype html>
<html lang="en">
<head>
    <meta charset="utf-8">
    <title>@Model.Title</title>
    <meta name="viewport" content="width=device-width, initial-scale=1">
    @if (Model.RefreshSeconds > 0)
    {
        <meta http-equiv="refresh" content="@Model.RefreshSeconds">
    }
    <link rel="stylesheet" href="/site.css">
</head>
<body>
<header class="site-header">
    <h1>Wired Meteostation</h1>
    <nav>
        <a href="/">Dashboard</a>
        <a href="/stations">Stations</a>
        <a href="/history">History</a>
        <a href="/alerts">Alerts</a>
        <a href="/status">Status</a>
    </nav>
</header>

<main>
    @await RenderBodyAsync()
</main>

<footer class="site-footer">
    <small>Generated at @Model.GeneratedAtUtc.ToString("u", CultureInfo.InvariantCulture)</small>
</footer>
</body>
</html>
```

`LayoutView.cs`

```csharp
public sealed record LayoutView(
    string Title,
    DateTimeOffset GeneratedAtUtc,
    int RefreshSeconds = 10);
```

---

## 11. Dashboard slice

`Slices/Dashboard.cshtml`

```cshtml
@inherits RazorSlice<DashboardView>
@implements IUsesLayout<Layout, LayoutView>

<section class="summary">
    <article class="card">
        <strong>@Model.AdapterCount</strong>
        <span>FT232H adapters</span>
    </article>
    <article class="card">
        <strong>@Model.HealthySensorCount / @Model.ConfiguredSensorCount</strong>
        <span>healthy sensors</span>
    </article>
    <article class="card">
        <strong>@Model.ActiveAlerts.Length</strong>
        <span>active alerts</span>
    </article>
</section>

<section class="reading-grid">
@for (var i = 0; i < Model.Stations.Length; i++)
{
    var station = Model.Stations[i];

    <article class="station-card @CssForQuality(station.Quality)">
        <h2>@station.StationId</h2>
        <p>@station.Location</p>

        <dl>
            <dt>Temperature</dt>
            <dd>@Format(station.TemperatureC, station.Fields.HasFlag(ReadingFieldFlags.Temperature), "0.00") °C</dd>

            <dt>Humidity</dt>
            <dd>@Format(station.HumidityPercent, station.Fields.HasFlag(ReadingFieldFlags.Humidity), "0.00") %</dd>

            <dt>Pressure</dt>
            <dd>@Format(station.PressureHPa, station.Fields.HasFlag(ReadingFieldFlags.Pressure), "0.00") hPa</dd>

            <dt>Gas resistance</dt>
            <dd>@Format(station.GasResistanceOhms, station.Fields.HasFlag(ReadingFieldFlags.GasResistance), "0") Ω</dd>
        </dl>

        @if (station.IsWarmup)
        {
            <p class="status-warn">Gas sensor warming up</p>
        }

        <a href="/stations/@station.StationId">Details</a>
    </article>
}
</section>

@functions {
    public LayoutView LayoutModel => new(
        "Wired Meteostation",
        Model.GeneratedAtUtc,
        RefreshSeconds: 10);

    private static string Format(double value, bool hasValue, string format) =>
        hasValue ? value.ToString(format, CultureInfo.InvariantCulture) : "n/a";

    private static string CssForQuality(ReadingQuality quality) => quality switch
    {
        ReadingQuality.Good => "quality-good",
        ReadingQuality.Warmup => "quality-warmup",
        ReadingQuality.Suspicious => "quality-warn",
        ReadingQuality.Failed => "quality-bad",
        _ => "quality-unknown"
    };
}
```

---

## 12. Minimal API routing with RazorSlices

`Program.cs`

```csharp
using MeteoStation.Host.Slices;

var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.AddMeteoStationConfiguration(builder.Configuration);
builder.Services.AddMeteoStationHardware();
builder.Services.AddMeteoStationStorage();
builder.Services.AddMeteoStationRules();

builder.Services.AddHostedService<AdapterFleetService>();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseStaticFiles();

app.MapGet("/", async (IReadingStore store, IAlertStore alerts, CancellationToken ct) =>
{
    DashboardView model = await DashboardQuery.LoadAsync(store, alerts, ct);
    return Dashboard.Create(model);
});

app.MapGet("/stations", async (IReadingStore store, CancellationToken ct) =>
{
    StationsView model = await StationQuery.LoadAsync(store, ct);
    return Stations.Create(model);
});

app.MapGet("/stations/{stationId}", async (
    string stationId,
    IReadingStore store,
    CancellationToken ct) =>
{
    StationDetailView? model = await StationQuery.LoadDetailAsync(stationId, store, ct);

    return model is null
        ? Results.NotFound()
        : StationDetail.Create(model);
});

app.MapGet("/history", async (
    string? stationId,
    string? range,
    IReadingStore store,
    CancellationToken ct) =>
{
    HistoryView model = await HistoryQuery.LoadAsync(stationId, range, store, ct);
    return History.Create(model);
});

app.MapGet("/charts/{metric}.svg", async (
    string metric,
    string stationId,
    string? range,
    IReadingStore store,
    CancellationToken ct) =>
{
    ServerSvgChart chart = await ChartQuery.LoadAsync(metric, stationId, range, store, ct);
    return Results.Text(chart.ToSvg(), "image/svg+xml");
});

app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");

app.Run();
```

In .NET 10+, RazorSlices can also be returned with the `Results.RazorSlice<TSlice>()` family, but using the generated `SliceName.Create(model)` proxy method is clear and strongly typed.

---

## 13. HTML5/CSS3-only interaction model

No client-side JavaScript is required.

Use:

```text
ordinary GET links
ordinary HTML forms
server-side filtering
server-side sorting
server-side pagination
meta refresh
server-rendered SVG charts
CSS grid/flexbox
CSS status indicators
```

Example history filter:

```cshtml
<form method="get" action="/history" class="toolbar">
    <label>
        Station
        <select name="stationId">
            @for (var i = 0; i < Model.Stations.Length; i++)
            {
                <option value="@Model.Stations[i].StationId">@Model.Stations[i].StationId</option>
            }
        </select>
    </label>

    <label>
        Range
        <select name="range">
            <option value="1h">1 hour</option>
            <option value="24h">24 hours</option>
            <option value="7d">7 days</option>
        </select>
    </label>

    <button type="submit">Show</button>
</form>
```

---

## 14. Server-rendered SVG charts

Endpoint:

```text
GET /charts/temperature.svg?stationId=desk-01&range=24h
```

Use in slice:

```html
<img src="/charts/temperature.svg?stationId=@Model.StationId&amp;range=24h"
     alt="Temperature chart for @Model.StationId over last 24 hours">
```

This keeps chart rendering AOT-friendly and JavaScript-free.

---

## 15. Allocation policy with RazorSlices

RazorSlices already targets low-allocation unbuffered rendering. The project should still follow these rules:

```text
Use readonly record struct for hot acquisition values.
Use sealed record/class page models for UI models.
Use arrays rather than LINQ materialization in hot loops.
Use Span<T> only for synchronous stack-bound operations.
Use ValueTask<T> when sync completion is common.
Use prepared SQLite commands in AOT profile.
Use source-generated JSON for JSON API endpoints.
Do not allocate CSV rows with string.Join in hot loops.
Do not use per-sample File.AppendAllText.
```

### Correct `Span<T>` usage

```csharp
static bool TryReadChipId(I2cDevice device, out byte chipId)
{
    chipId = 0;

    Span<byte> register = stackalloc byte[] { 0xD0 };
    Span<byte> response = stackalloc byte[1];

    device.WriteRead(register, response);
    chipId = response[0];

    return chipId == 0x61;
}
```

### Correct `ValueTask<T>` usage

```csharp
public ValueTask<RawBme680Reading> ReadAsync(CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();

    RawBme680Reading reading = ReadSynchronously();

    return ValueTask.FromResult(reading);
}
```

### Correct record struct hot-path model

```csharp
[Flags]
public enum ReadingFieldFlags : byte
{
    None = 0,
    Temperature = 1,
    Humidity = 2,
    Pressure = 4,
    GasResistance = 8
}

public readonly record struct RawBme680Reading(
    DateTimeOffset ObservedAtUtc,
    double TemperatureC,
    double HumidityPercent,
    double PressureHPa,
    double GasResistanceOhms,
    ReadingFieldFlags Fields,
    double ReadDurationMs);
```

---

## 16. AOT-safe storage model

Prefer `Microsoft.Data.Sqlite` with explicit SQL over EF Core for the Native AOT host.

```csharp
public interface IReadingStore
{
    ValueTask InitializeAsync(CancellationToken cancellationToken);

    ValueTask AppendAsync(
        in ProcessedWeatherReading reading,
        CancellationToken cancellationToken);

    ValueTask<DashboardView> GetDashboardAsync(CancellationToken cancellationToken);
}
```

For direct SQL, reuse commands and parameters instead of creating SQL commands per sample.

---

## 17. Source-generated JSON

Even though the UI is HTML, keep JSON endpoints for diagnostics and export.

```csharp
[JsonSerializable(typeof(AdapterStatusView[]))]
[JsonSerializable(typeof(StationLatestView[]))]
[JsonSerializable(typeof(AlertView[]))]
internal sealed partial class MeteoJsonContext : JsonSerializerContext;
```

Register in `Program.cs`:

```csharp
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(
        0,
        MeteoJsonContext.Default);
});
```

---

## 18. Native AOT publish

For Raspberry Pi 3 64-bit OS:

```bash
dotnet publish src/MeteoStation.Host/MeteoStation.Host.csproj \
  -c Release \
  -r linux-arm64 \
  -p:PublishAot=true \
  --self-contained true
```

For Raspberry Pi 3 32-bit OS:

```bash
dotnet publish src/MeteoStation.Host/MeteoStation.Host.csproj \
  -c Release \
  -r linux-arm \
  -p:PublishAot=true \
  --self-contained true
```

For Windows x64:

```bash
dotnet publish src/MeteoStation.Host/MeteoStation.Host.csproj \
  -c Release \
  -r win-x64 \
  -p:PublishAot=true \
  --self-contained true
```

---

## 19. Updated implementation phases

### Phase 1 — Refactor current console prototype

```text
remove --cs-c7 path
remove C0 LED path
keep FTDI serial detection
keep BME680 0x76/0x77 chip-id detection
move reading code behind II2cWeatherSensor
replace CSV string.Join with direct writer or SQLite
```

### Phase 2 — Add topology configuration

```text
support 1-5 adapters
support 1-2 sensors per adapter
match adapters by serial number
read same bus sequentially
throttle global adapter concurrency
```

### Phase 3 — Add SQLite direct SQL storage

```text
weather_readings
sensor_status
alert_events
prepared insert command
range queries for dashboard
```

### Phase 4 — Add RazorSlices UI

```text
Dashboard.cshtml
Stations.cshtml
StationDetail.cshtml
History.cshtml
Alerts.cshtml
Status.cshtml
Layout.cshtml
CSS-only styling
```

### Phase 5 — Add server-rendered SVG charts

```text
temperature.svg
humidity.svg
pressure.svg
gas-resistance.svg
```

### Phase 6 — Add Native AOT build validation

```text
publish win-x64
publish linux-x64
publish linux-arm64
publish linux-arm
test on Raspberry Pi 3
fix trim/AOT warnings
```

---

## 20. Final UI decision

| Requirement | Decision |
|---|---|
| No JavaScript | Yes |
| HTML5 + CSS3 only | Yes |
| Razor syntax | Yes, via RazorSlices |
| MVC | No |
| Razor Pages | No |
| Blazor | No |
| Native AOT | Yes |
| Raspberry Pi 3 | Yes |
| Server-rendered SVG charts | Yes |
| Minimal APIs | Yes |
| One consistent UI model | Yes |

---

## 21. References

- RazorSlices GitHub: https://github.com/DamianEdwards/RazorSlices
- RazorSlices NuGet: https://www.nuget.org/packages/RazorSlices
- ASP.NET Core Native AOT support: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/native-aot
- .NET Native AOT deployment: https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/
- .NET memory and spans guidelines: https://learn.microsoft.com/en-us/dotnet/standard/memory-and-spans/memory-t-usage-guidelines
- .NET IoT FT232H USB guide: https://learn.microsoft.com/en-us/dotnet/iot/usb
