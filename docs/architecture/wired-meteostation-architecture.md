# Wired Meteostation Architecture & Integration Manual

- **Project:** Wired BME680 / FT232H Meteostation
- **Runtime:** .NET 10 / C# 14
- **UI:** RazorSlices, HTML5, CSS3, no JavaScript
- **Deployment targets:** Windows, Linux x64, Linux ARM 32-bit runtime process targets, Linux ARM64, Raspberry Pi 3-class and newer 64-bit hosts
- **Architecture:** local-first, wired, no MQTT, no cloud, no Wi-Fi, no MCU firmware

---

## 1. Core Architecture Decisions

### 1.1 USB-to-I²C Bridge & Hardware Interaction
The system uses FT232H adapters as a USB-to-I²C bridge. The host machine owns acquisition, storage, rules, and UI. There is no MQTT, no Azure IoT Hub, no wireless firmware, and no MCU. The acquisition is handled by a background service polling the sensors sequentially over each bus and concurrently across multiple FT232H adapters.

### 1.2 RazorSlices for Server-Rendered UI
**RazorSlices** is the primary server-rendered UI technology. This results in:
- ASP.NET Core Minimal APIs
- RazorSlices `.cshtml` templates
- HTML5 + CSS3 (No Client-side JavaScript)
- Native AOT-compatible deployment path (explicitly compiled slice proxies)

Live areas are streamed through iframe documents rather than browser-side JavaScript. The parent pages are normal server-rendered pages; iframe endpoints stream append-only snapshot documents and occasionally ask the browser to refresh the iframe to keep DOM growth bounded.

---

## 2. Solution Component Architecture

```text
┌──────────────────────────────────────────────────────────────┐
│ MeteoStation.Host                                            │
│                                                              │
│  Minimal APIs                                                │
│    ├── HTML endpoints returning RazorSlices                  │
│    ├── SVG chart endpoints returning server-rendered SVG     │
│    ├── JSON API endpoints for diagnostics/export             │
│    ├── management POST endpoints guarded by network/origin   │
│    └── health endpoints                                      │
│                                                              │
│  RazorSlices UI                                              │
│    ├── Dashboard.cshtml                                      │
│    ├── Stations.cshtml                                       │
│    ├── StationDetail.cshtml                                  │
│    ├── History.cshtml                                        │
│    ├── Alerts.cshtml / Failures.cshtml                       │
│    ├── Status.cshtml / Settings.cshtml                       │
│    ├── Live*Snapshot.cshtml iframe snapshots                 │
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
│    ├── SQLite readings, alerts, statuses, failures, settings │
│    └── JSONL fallback for durable append failures            │
│                                                              │
└──────────────────────────────────────────────────────────────┘
```

The ASP.NET Core host is the composition root. `Program.cs` uses `WebApplication.CreateSlimBuilder`, registers configuration, hardware, sensors, pipeline, storage, rules, acquisition, observability, live-frame rendering, HSTS, forwarded headers, security headers, static files, endpoint groups, and health checks.

### 2.1 Endpoint Surface

HTML pages:

- `/`
- `/stations`
- `/stations/{stationId}`
- `/history`
- `/alerts`
- `/failures`
- `/status`
- `/settings`
- `/charts/{metric}.svg`

JSON and operational endpoints:

- `/export`
- `/api/diagnostics/adapters`
- `/api/diagnostics/stations`
- `/api/diagnostics/alerts`
- `/health/live`
- `/health/ready`

Live iframe endpoints:

- `/live/dashboard/frame`
- `/live/stations/frame`
- `/live/stations/{stationId}/detail`
- `/live/stations/{stationId}/summary`
- `/live/stations/{stationId}/charts`
- `/live/command-complete`

Management mutation endpoints:

- `POST /settings`
- `POST /adapters/{serial}/reconnect`

Management requests are restricted to loopback/private-network clients unless `MeteoStation:Security:AllowPublicManagement` is explicitly enabled. Browser-originating POSTs also use same-origin checks.

### 2.2 Runtime Settings

Startup defaults come from `appsettings.json` and environment/configuration providers. Runtime-editable settings are persisted in SQLite as `MeteoStationRuntimeSettings` and can override acquisition cadence, I²C frequency, warmup, adapter retry, max adapter concurrency, UI cadence/text glow, rule thresholds, and runtime adapter names/cadence.

The data root controls where relative database, fallback JSONL, and log paths resolve. Use `--dataRoot <path>` for services, containers, and development runs that should not write into the working directory.

---

## 3. Supported Scale Range & Topologies

### 3.1 Minimal Topology
```text
Host
  └── FT232H serial FT1LWXOI
        └── BME680 at 0x76
```

### 3.2 Dual-Sensor Topology
```text
Host
  └── FT232H serial FT1LWXOI
        ├── BME680 at 0x76
        └── BME680 at 0x77
```

### 3.3 Supported Envelope
```text
Host / Raspberry Pi 3-class or newer
  └── USB hub
        ├── FT232H #1 -> BME680 0x76 + BME680 0x77
        ├── FT232H #2 -> BME680 0x76 + BME680 0x77
        ├── FT232H #3 -> BME680 0x76 + BME680 0x77
        ├── FT232H #4 -> BME680 0x76 + BME680 0x77
        └── FT232H #5 -> BME680 0x76 + BME680 0x77
```
- Maximum supported envelope documented for this solution: **5 FT232H adapters × 2 BME680 addresses = 10 BME680 endpoints**.
- **Concurrency & Throttling Rules:**
  - Same FT232H bus → sequential reads
  - Different FT232H adapters → concurrent workers with global throttling
  - Adapter identity → FTDI serial number
  - Sensor identity → adapter serial + I²C address + configured station ID

---

## 4. Wiring Rules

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

## 5. Performance and Allocation Policy

To ensure low latency and high reliability, particularly when running under Native AOT:
1. **Model Choices:** Use `readonly record struct` for small hot/transport acquisition values and `sealed record` or `class` for larger page models.
2. **Spans:** Use `Span<T>` and `stackalloc` only for synchronous stack-bound operations (e.g. read/write registers).
3. **ValueTasks:** Return `ValueTask<T>` from frequently invoked asynchronous methods when synchronous completion is common.
4. **Zero-allocation Loops:** Avoid LINQ materializations or `string.Join` operations inside hot loops.
5. **Durable Writes:** Accepted readings are persisted to SQLite. JSONL fallback is reserved for durable append failures so a storage outage does not silently discard processed readings.
6. **Live UI Budgeting:** Live iframe streams append snapshots and reconnect after a byte/time/snapshot budget to avoid unbounded DOM growth.

---

## 6. Native AOT & Trimming Compliance

The host project enables Native AOT by default, and build warnings plus trim analyzers are treated as build-breaking signals. Publish AOT frequently when changing host, JSON, RazorSlices, hardware, or storage code.

### 6.1 AOT-Safe Storage
Direct SQL commands using `CsSqlite` are used instead of EF Core. SQLite owns readings, alerts, sensor statuses, failure events, and runtime settings.

### 6.2 Source-Generated JSON Serialization
JSON endpoints used for diagnostics/export utilize source-generated serialization. The type info resolvers are registered explicitly in `Program.cs`:
```csharp
[JsonSerializable(typeof(AdapterStatusView[]))]
[JsonSerializable(typeof(StationLatestView[]))]
[JsonSerializable(typeof(AlertView[]))]
internal sealed partial class MeteoJsonContext : JsonSerializerContext;
```

---

## 7. Release Publish RIDs
Common publish targets are:
- **Windows x64:** `win-x64`
- **Linux x64:** `linux-x64`
- **Linux ARM64 (64-bit Pi):** `linux-arm64`
- **Linux ARM (32-bit runtime process target):** `linux-arm`, using JIT/self-contained output with `-p:PublishAot=false`

Treat the RID as the target OS/process architecture, not as a physical CPU label.
