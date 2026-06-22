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

### Prerequisites & Requirements

This application has different requirements depending on whether you are **developing** the software or **hosting/running** the application.

#### Development Requirements (Building & Modifying)
- **Developer Machine**: Windows, macOS, or Linux.
- **Required Software**: [.NET 10.0 SDK](https://dotnet.microsoft.com/download) (contains the compiler, MSBuild, and tools).
- **Tooling Setup**: Visual Studio, VS Code, or Rider with C# Dev Kit.

#### Runtime & Host Requirements (Running the App)
- **Runtime Dependency**:
  - **Native AOT deployment** (`publishaot` target): **No .NET SDK or Runtime is required** on the host. The output is a self-contained, native executable.
  - **Self-contained deployment** (`publish` target with `--self-contained true`): **No .NET SDK or Runtime is required** on the host.
  - **Framework-dependent deployment** (`publish` target): Requires [.NET 10.0 ASP.NET Core Runtime](https://dotnet.microsoft.com/download) installed on the host.
- **Hardware Integration**:
  - Physical access to a USB port (for the FT232H adapter).
  - FTDI drivers installed: D2XX drivers on Windows, or `libftdi` / `libusb` on Linux (with appropriate `udev` rules for non-root USB device access).
  - *Note*: If no adapter is plugged in, the application will still launch and run, but will log warnings that the sensor hardware was not found.

#### Common Host Compatibility Table

| Host Platform | CPU Architecture | Host OS | Requires .NET Install? | Native AOT Support? | FT232H Hardware Driver / Access |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Development PC (Win/Linux/Mac)** | x86_64 / ARM64 | Windows, Linux, macOS | Yes (**SDK 10.0** required to build) | Yes (for host platform) | FTDI D2XX (Windows) / `libftdi` + `udev` permissions (Linux) |
| **Raspberry Pi 2 (v1.1)** | ARMv7 (32-bit) | Linux (32-bit) | None if self-contained (`linux-arm`), otherwise **ASP.NET Core 10.0 Runtime** | **No** (32-bit ARM JIT only) | `udev` rule for USB device access |
| **Raspberry Pi 2 (v1.2) / Pi 3** | ARMv8 (64-bit CPU) | Linux (32-bit OS) | None if self-contained (`linux-arm`), otherwise **ASP.NET Core 10.0 Runtime** | **No** (Running 32-bit OS) | `udev` rule for USB device access |
| **Raspberry Pi 2 (v1.2) / Pi 3** | ARMv8 (64-bit CPU) | Linux (64-bit OS) | None if self-contained (`linux-arm64` / AOT), otherwise **Runtime** | **Yes** (`publishaot` target) | `udev` rule for USB device access |
| **Raspberry Pi 4 / Pi 5 / Zero 2 W** | ARMv8/v9 (64-bit) | Linux (64-bit OS) | None if self-contained (`linux-arm64` / AOT), otherwise **Runtime** | **Yes** (`publishaot` target) | `udev` rule for USB device access |
| **Linux Server / VM / Cloud** | x86_64 / ARM64 | Linux / Docker | None if self-contained / AOT, otherwise **Runtime** | **Yes** | USB passthrough required (if physical sensor needed) |

> [!TIP]
> **Can a Raspberry Pi 2 run it?** Yes! A Raspberry Pi 2 (even the original v1.1 ARMv7) can run the app using the standard JIT runtime. You can publish it using `dotnet run Build.cs publish linux-arm Release -- --self-contained true` so that no .NET runtime needs to be installed on the Pi 2.

> [!WARNING]
> **Unsupported Hardware (ARMv6)**: Older Broadcom BCM2835 devices like the **Raspberry Pi 1** and the original **Raspberry Pi Zero / Zero W** use the **ARMv6** instruction set. .NET 10 requires a minimum of **ARMv7** for 32-bit compilation, meaning they are **not compatible** and will crash with an illegal instruction error.

#### Minimum Hardware Requirements (Single Device Topology)
To run the application in a minimal single-device topology:
1. **1 × Host Device**: Any of the compatible systems above (e.g. Raspberry Pi 2+). RAM consumption is minimal (< 50MB), so 256MB/512MB RAM is plenty.
2. **1 × Adafruit FT232H USB/I²C Adapter**: Plugged into the host's USB port.
3. **1 × BME680 Sensor**: Connected to the FT232H adapter via I²C pins.
4. **Wiring & Power**: Connecting wires as shown in the [Topologies](#topologies) section.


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
# or run any specific project by name/path:
dotnet run Build.cs project MeteoStation.Host
# or directly:
dotnet run --project src/App/MeteoStation.Host/MeteoStation.Host.csproj
```

Open `http://localhost:5080` unless you override `ASPNETCORE_URLS`.

### Test

```shell
dotnet run Build.cs -- test -c Release
dotnet run Build.cs coverage
```

### Publish

Publish the application using the build runner:
```shell
# Standard publish (defaulting to local RID, Release build):
dotnet run Build.cs publish

# Cross-publish to a specific RID and configuration:
dotnet run Build.cs publish linux-arm64 Release

# Publish with Native AOT enabled:
dotnet run Build.cs publishaot linux-arm64 Release

# Pass extra flags to dotnet publish using '--' separator:
dotnet run Build.cs publishaot linux-arm64 Release -- --self-contained true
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

## Deployment

There are several ways to deploy the MeteoStation host, depending on your platform and requirements.

### 1. Cross-Platform Runner (Windows, Linux, macOS)

You can launch the pre-published release binary directly on any platform using the task runner:

```shell
# Publishes (if not already done) and runs the release binary for your current RID:
dotnet run Build.cs start

# Run a specific runtime identifier:
dotnet run Build.cs start linux-arm64
```

### 2. Docker Container (Cross-Platform)

For containerized deployments on any host (including those without systemd), a multi-stage [Dockerfile](file:///c:/Users/Bia/source/repos/MeteoDeveloped/MeteoStationDeveloped/Dockerfile) is provided in the repository root.

**Build the image:**
```shell
docker build -t meteostation:latest .
```

**Run the container:**
Since the host needs access to hardware interfaces (FT232H USB/I²C adapters), you must map the USB and/or I²C devices to the container:
```shell
# Running with USB/device access on Linux:
docker run -d \
  --name meteostation \
  -p 5080:5080 \
  --device /dev/bus/usb \
  --restart unless-stopped \
  meteostation:latest
```

### 3. Linux Systemd Service (Systemd-based Linux only)

For permanent service installation on systemd-compatible Linux systems (e.g. Raspberry Pi OS, Debian, Ubuntu), a unit file is provided at [deploy/systemd/meteostation.service](file:///c:/Users/Bia/source/repos/MeteoDeveloped/MeteoStationDeveloped/deploy/systemd/meteostation.service).

#### Installation Steps:

1. **Publish the App** (e.g. for ARM64):
   ```shell
   dotnet run Build.cs publishaot linux-arm64 Release
   ```

2. **Copy files** to the target application directory:
   ```shell
   sudo mkdir -p /opt/meteostation
   sudo cp -r publish/linux-arm64/* /opt/meteostation/
   ```

3. **Configure a system user and stable data directory**:
   ```shell
   # Create a system user with no login shell
   sudo useradd -r -s /bin/false meteostation

   # Create a persistent data root for the SQLite database, fallback JSONL, and logs
   sudo mkdir -p /var/lib/meteostation

   # Change folder ownership
   sudo chown -R meteostation:meteostation /opt/meteostation /var/lib/meteostation
   ```

4. **Install and enable the service**:
   ```shell
   # Copy service file
   sudo cp deploy/systemd/meteostation.service /etc/systemd/system/
   
   # Load, start, and enable service to start on boot
   sudo systemctl daemon-reload
   sudo systemctl enable --now meteostation.service
   ```

   The bundled service uses `/opt/meteostation` for the published binaries and passes `--dataRoot /var/lib/meteostation` so the SQLite database, fallback JSONL, and rolling logs survive binary upgrades. If you launch the binary manually, you can pin the data location the same way with `--dataRoot /path/to/runtime-data`.

5. **Monitor logs & status**:
   ```shell
   sudo systemctl status meteostation.service
   sudo journalctl -u meteostation.service -f
   ```

## License

[MIT](https://github.com/Bia10/Meteostation/blob/main/LICENSE) © Bia10 2026
