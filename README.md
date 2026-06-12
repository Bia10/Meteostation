# MeteoStation

![.NET](https://img.shields.io/badge/net10.0-5C2D91?logo=.NET&labelColor=gray)
![C#](https://img.shields.io/badge/C%23-14.0-239120?labelColor=gray)
[![Build Status](https://github.com/Bia10/Meteostation/actions/workflows/dotnet.yml/badge.svg?branch=main)](https://github.com/Bia10/Meteostation/actions/workflows/dotnet.yml)
[![License](https://img.shields.io/github/license/Bia10/Meteostation)](https://github.com/Bia10/Meteostation/blob/main/LICENSE)

Wired local meteostation host for BME680 sensors via Adafruit FT232H USB/I²C adapters.

## Architecture

```
src/
├── Core/           Shared abstractions and observability primitives
├── Config/         Settings loading and environment options validation
├── Domain/         Weather rules and telemetry warning logic
├── Infrastructure/ Hardware drivers (FT232H, BME680), sensor fleet worker, and SQLite/JSONL storage
├── Application/    Pipeline use-case orchestration and data routing
└── App/            Executable entry point, DI composition root, and web dashboard host
```

## Getting Started

### Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download)

### Setup

Restores local tools on first run:
```shell
dotnet run Build.cs format
```

### Build

```shell
dotnet run Build.cs build Release
```

### Run

```shell
dotnet run Build.cs run
# or directly:
dotnet run --project src/App/MeteoStation.Host/MeteoStation.Host.csproj
```

Open `http://localhost:5080` unless you override `ASPNETCORE_URLS`.

### Test

```shell
dotnet run Build.cs -- test -c Release
dotnet run Build.cs coverage
```

### Diagnostics

```shell
dotnet run --project tools/Ft232hDiagnostics/Ft232hDiagnostics.csproj
```

### Native AOT publish examples

```shell
dotnet publish src/App/MeteoStation.Host/MeteoStation.Host.csproj -c Release -r linux-arm64 -p:PublishAot=true --self-contained true
```

## Topologies

- **Minimal:** 1 FT232H + 1 BME680 at `0x76`
- **Dual bus:** 1 FT232H + 2 BME680 at `0x76` and `0x77`
- **Planned maximum:** 5 FT232H adapters on a USB hub × 2 BME680 each = 10 sensor endpoints

### Final wiring

```text
FT232H 3V       -> BME680 VCC
FT232H GND      -> BME680 GND
FT232H D0/SCL   -> BME680 SCL
FT232H D1/D2    -> BME680 SDA
FT232H GND      -> BME680 SDO      // address 0x76
FT232H 3V       -> BME680 CS       // permanent I²C mode
```

Second sensor on same FT232H: connect its SDO to 3V for address `0x77`.

## Solution Structure

| Layer | Projects | Depends On |
| --- | --- | --- |
| `Core` | `MeteoStation.Abstractions`, `MeteoStation.Observability` | (none — leaf layer) |
| `Config` | `MeteoStation.Configuration` | Core |
| `Domain` | `MeteoStation.Rules` | Core, Config |
| `Infrastructure` | `MeteoStation.Acquisition`, `MeteoStation.Hardware.Ft232h`, `MeteoStation.Hardware.Sensors`, `MeteoStation.Storage.Jsonl`, `MeteoStation.Storage.Sqlite` | Core, Config, Application |
| `Application` | `MeteoStation.Pipeline` | Core, Config |
| `App` | `MeteoStation.Host` | All layers |

## Development

All common operations are available via `Build.cs` task runner:
```shell
dotnet run Build.cs help
```

### Code Formatting

This project uses **CSharpier** (opinionated C# formatter) and **`dotnet format`** (code style and Roslyn analyzers):
```shell
# Auto-format everything:
dotnet run Build.cs format

# Check only (CI-style, no changes):
dotnet run Build.cs format check
```

### Solution Filters

To load a subset of the solution in your IDE:
- `Core.slnf` — Core layer only
- `Domain.slnf` — Domain + dependencies + tests
- `Application.slnf` — Full application and infrastructure stack + tests

## License

[MIT](https://github.com/Bia10/Meteostation/blob/main/LICENSE) © Bia10 2026
