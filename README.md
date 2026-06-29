# MeteoStation

![.NET](https://img.shields.io/badge/net10.0-5C2D91?logo=.NET&labelColor=gray)
![C#](https://img.shields.io/badge/C%23-14.0-239120?labelColor=gray)
[![Build Status](https://github.com/Bia10/Meteostation/actions/workflows/dotnet.yml/badge.svg?branch=main)](https://github.com/Bia10/Meteostation/actions/workflows/dotnet.yml)
[![License](https://img.shields.io/github/license/Bia10/Meteostation)](https://github.com/Bia10/Meteostation/blob/main/LICENSE)

Wired, local-first weather station host for BME680 sensors connected through Adafruit FT232H USB/I²C adapters. The app runs acquisition, enrichment, rules, storage, diagnostics, and a server-rendered dashboard in one ASP.NET Core host.

<img width="2540" height="1355" alt="image" src="https://github.com/user-attachments/assets/8486723a-a731-4c79-b37d-cd4c15a5b51b" />
<img width="2545" height="1353" alt="image" src="https://github.com/user-attachments/assets/41115aee-1f40-4e87-a9c7-69c488195b23" />


## What It Does

- Polls one or more FT232H adapters and up to two BME680 sensors per adapter.
- Stores readings in SQLite and writes JSONL fallback records when pipeline storage fails.
- Computes meteorology, warning rules, station status, pressure trends, and gas-score/event views from the BME680 stream.
- Serves a no-JavaScript RazorSlices dashboard with live iframe streams, SVG charts, settings pages, history, alert, and failure views.
- Exposes diagnostics JSON and health endpoints for operations.
- Publishes as a Native AOT-friendly application by default.

## Architecture

The backend is just simple .NET Core host.
The frontend is a pure C# NativeAOT hypermedia app as such once built it has none need for any kind of runetime/sdk or js/node/blazor
a bare minimum to be able to present the frontend is just webkit able to handle basic HTML5 + CSS3.

```text
src/
├── Core/           Shared abstractions and observability primitives
├── Config/         Settings loading, runtime overrides, and options validation
├── Domain/         Meteorology calculations and weather warning rules
├── Infrastructure/ Acquisition workers, FT232H/BME680 hardware, SQLite, and JSONL storage
├── Application/    Telemetry pipeline orchestration and event routing
└── App/            ASP.NET Core host, DI composition root, endpoints, and RazorSlices UI
```

Detailed design notes live in:

- [Wired architecture manual](docs/architecture/wired-meteostation-architecture.md)
- [Meteorology reference](docs/architecture/meteorology.md)
- [Frontend/no-JS implementation notes](docs/architecture/frontendResearch.md)

## Getting Started

### Development Requirements

- Windows, macOS, or Linux.
- .NET 10 SDK matching [global.json](global.json). The current pinned SDK is `10.0.300`.
- Visual Studio, VS Code, or Rider with C# tooling.

### Runtime Requirements

The host project has `PublishAot` enabled and the build runner also passes `PublishAot=true`, so `publish`, `publishaot`, and `start` all default to Native AOT release output.

- Native AOT release output: no .NET runtime is required on the target host.
- JIT self-contained output: no .NET runtime is required, but publish with `-p:PublishAot=false --self-contained true`.
- Framework-dependent output: requires the ASP.NET Core 10 runtime, and should be produced with `-p:PublishAot=false`.
- Docker deployment: requires Docker on the host; the multi-stage [Dockerfile](Dockerfile) performs the SDK build inside the container image.

Hardware access requires:

- A USB port for each FT232H adapter or USB hub.
- FTDI access on the host: D2XX drivers on Windows, or `libftdi`/`libusb` plus suitable `udev` rules on Linux.
- A BME680 wired to the FT232H adapter over I²C.

If no adapter is connected, the app still starts and reports unavailable hardware in logs/status views.

### Host Compatibility

| Host | Recommended RID | Notes |
| --- | --- | --- |
| Windows development PC | `win-x64` | Build, run, and publish locally with the .NET SDK. |
| Linux development PC/server | `linux-x64` or `linux-arm64` | Native AOT release output is the default publish path. |
| macOS development PC | `osx-x64` or `osx-arm64` | Useful for development; validate hardware access separately. |
| Raspberry Pi 2 v1.1 or other ARMv7 Linux host | `linux-arm` | Use JIT/self-contained output with `-p:PublishAot=false`; avoid the default AOT publish path unless verified on the target toolchain. |
| Raspberry Pi 3/4/5 or Zero 2 W with 64-bit OS | `linux-arm64` | Preferred Raspberry Pi deployment target. |
| Raspberry Pi 1 or original Zero/Zero W | Not targeted | ARMv6 hardware is outside the documented .NET target set for this repo. |

RIDs describe the target OS and process architecture. Choose `linux-arm64` for a 64-bit OS/runtime process and `linux-arm` for a 32-bit ARM runtime process; do not choose solely from the physical CPU capability.

### Minimum Hardware

1. One compatible host device.
2. One Adafruit FT232H USB/I²C adapter.
3. One BME680 sensor at address `0x76`.
4. Wiring as shown in [Topologies](#topologies).

## Common Commands

### Setup

Restore local tools and normalize formatting:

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
dotnet run Build.cs run Release
dotnet run Build.cs project MeteoStation.Host
dotnet run --project src/App/MeteoStation.Host/MeteoStation.Host.csproj
```

Open `http://localhost:5080` unless `urls` or `ASPNETCORE_URLS` is overridden.

Use `--` after `Build.cs` when forwarding option-style arguments through the file-based task runner:

```shell
dotnet run Build.cs -- run Release --dataRoot .runtime-data
```

### Test

This repository uses TUnit on Microsoft.Testing.Platform, not VSTest.

```shell
dotnet run Build.cs -- test -c Release --timeout 10m
dotnet run Build.cs coverage
```

Use TUnit tree-node filters instead of VSTest `--filter`:

```shell
dotnet run Build.cs -- test -c Release --treenode-filter "/*/*/OptionsValidationTests/*"
```

### Publish

```shell
# Native AOT publish for the current process runtime identifier:
dotnet run Build.cs publish

# Native AOT publish for a specific RID:
dotnet run Build.cs publish linux-arm64 Release

# Alias for publish:
dotnet run Build.cs publishaot linux-arm64 Release

# Publish and start the release binary:
dotnet run Build.cs start linux-arm64

# Forward extra dotnet publish options:
dotnet run Build.cs -- publish linux-arm64 Release --self-contained true

# JIT/self-contained publish for a 32-bit ARM runtime process target:
dotnet run Build.cs -- publish linux-arm Release -p:PublishAot=false --self-contained true
```

Published files are written to `publish/<rid>/` unless an explicit output path is supplied.

## Configuration

Defaults live in [appsettings.json](src/App/MeteoStation.Host/appsettings.json). The `MeteoStation` section contains:

- `Storage`: SQLite connection string, JSONL fallback path, and retention.
- `Acquisition`: polling cadence, I²C bus speed, warmup, adapter retry, concurrency, and hardware auto-discovery.
- `Ui`: live dashboard/chart cadence and text-glow styling.
- `Security`: management endpoint exposure.
- `Rules`: frost, high humidity, pressure-drop, and offline thresholds.
- `Adapters`: optional explicit FT232H and BME680 topology.

Relative database, JSONL, and log paths resolve under the data root. The default data root is the process working directory; pin it for services and containers:

```shell
dotnet run Build.cs -- run Release --dataRoot .runtime-data
```

Example explicit adapter configuration:

```json
{
  "MeteoStation": {
    "Adapters": [
      {
        "Name": "main-bus",
        "Serial": "FT1LWXOI",
        "I2cFrequencyKHz": 100,
        "PeriodMs": 2000,
        "Sensors": [
          {
            "StationId": "office",
            "Location": "Office",
            "ElevationM": 245.0,
            "Kind": "bme680",
            "Address": "0x76"
          }
        ]
      }
    ]
  }
}
```

With hardware auto-discovery enabled, the app can start without explicit adapters. Explicit configuration is useful when stable station IDs, locations, elevations, or per-adapter cadence are required.

Management endpoints (`/settings` and adapter POST actions) are restricted to loopback/private-network clients by default. Set `MeteoStation:Security:AllowPublicManagement` only when the host is protected by your own trusted network boundary.

## Web UI and Endpoints

Pages:

- `/` dashboard
- `/stations` station overview
- `/stations/{stationId}` station detail and charts
- `/history` reading history
- `/alerts` warning history
- `/failures` pipeline/storage failure view
- `/status` runtime and hardware status
- `/settings` editable runtime settings
- `/charts/{metric}.svg` server-rendered SVG chart

Operational endpoints:

- `/export` latest-station JSON export
- `/api/diagnostics/adapters`
- `/api/diagnostics/stations`
- `/api/diagnostics/alerts`
- `/adapters/{serial}/reconnect` management POST for adapter reconnect requests
- `/health/live`
- `/health/ready`

Live UI documents are served from these iframe endpoints:

- `/live/dashboard/frame`
- `/live/stations/frame`
- `/live/stations/{stationId}/detail`
- `/live/stations/{stationId}/summary`
- `/live/stations/{stationId}/charts`
- `/live/command-complete`

The browser-side security policy sets `script-src 'none'`. Live updates are produced by server-rendered RazorSlices, append-only iframe streams, and controlled iframe refreshes, not client-side JavaScript.

## Topologies

- Minimal: 1 FT232H + 1 BME680 at `0x76`
- Dual bus: 1 FT232H + 2 BME680 at `0x76` and `0x77`
- Planned maximum: 5 FT232H adapters on a USB hub × 2 BME680 each = 10 sensor endpoints

### Final Wiring

```text
FT232H 3V       -> BME680 VCC
FT232H GND      -> BME680 GND
FT232H D0/SCL   -> BME680 SCL
FT232H D1/D2    -> BME680 SDA
FT232H GND      -> BME680 SDO      // address 0x76
FT232H 3V       -> BME680 CS       // permanent I²C mode
```

Second sensor on the same FT232H: connect its SDO to 3V for address `0x77`.

## Solution Structure

| Layer | Projects | Depends On |
| --- | --- | --- |
| `Core` | `MeteoStation.Abstractions`, `MeteoStation.Observability` | Observability depends on Abstractions |
| `Config` | `MeteoStation.Configuration` | Core |
| `Domain` | `MeteoStation.Meteorology`, `MeteoStation.Rules` | Core, Config |
| `Application` | `MeteoStation.Pipeline` | Core, Config, Domain |
| `Infrastructure` | `MeteoStation.Acquisition`, `MeteoStation.Hardware.Ft232h`, `MeteoStation.Hardware.Sensors`, `MeteoStation.Storage.Jsonl`, `MeteoStation.Storage.Sqlite` | Core, Config, Application |
| `App` | `MeteoStation.Host` | All layers |

## Development

All common operations are available through the C# file-based task runner:

```shell
dotnet run Build.cs help
```

### Code Formatting

The project uses CSharpier plus `dotnet format` style/analyzer checks:

```shell
dotnet run Build.cs format
dotnet run Build.cs format check
```

### Solution Filters

Use solution filters when loading a subset of the solution:

- `Core.slnf`: Core abstractions and observability.
- `Domain.slnf`: Core, configuration, meteorology, rules, and their tests.
- `Application.slnf`: Core, configuration, domain, infrastructure, pipeline, and non-host tests.

## Deployment

### Release Binary

Publish a release binary for the target RID, copy `publish/<rid>/` to the host, and run the executable:

```shell
dotnet run Build.cs publish linux-arm64 Release
./MeteoStation.Host --dataRoot /var/lib/meteostation
```

### Docker

Build the image:

```shell
docker build -t meteostation:latest .
```

Run with USB access and a persistent data volume:

```shell
docker run -d \
  --name meteostation \
  -p 5080:5080 \
  --device /dev/bus/usb \
  --mount source=meteostation-data,target=/data \
  --restart unless-stopped \
  meteostation:latest \
  --dataRoot /data
```

### Linux Systemd Service

A unit file is provided at [deploy/systemd/meteostation.service](deploy/systemd/meteostation.service).

1. Publish for the target host:

   ```shell
   dotnet run Build.cs publish linux-arm64 Release
   ```

2. Copy files to the target application directory:

   ```shell
   sudo mkdir -p /opt/meteostation
   sudo cp -r publish/linux-arm64/* /opt/meteostation/
   ```

3. Configure a system user and persistent data root:

   ```shell
   sudo useradd -r -s /bin/false meteostation
   sudo mkdir -p /var/lib/meteostation
   sudo chown -R meteostation:meteostation /opt/meteostation /var/lib/meteostation
   ```

4. Install and enable the service:

   ```shell
   sudo cp deploy/systemd/meteostation.service /etc/systemd/system/
   sudo systemctl daemon-reload
   sudo systemctl enable --now meteostation.service
   ```

   The bundled service uses `/opt/meteostation` for the binary and passes `--dataRoot /var/lib/meteostation`, so the SQLite database, fallback JSONL file, and rolling logs survive binary upgrades.

5. Monitor status and logs:

   ```shell
   sudo systemctl status meteostation.service
   sudo journalctl -u meteostation.service -f
   ```

## License

[MIT](https://github.com/Bia10/Meteostation/blob/main/LICENSE) © Bia10 2026
