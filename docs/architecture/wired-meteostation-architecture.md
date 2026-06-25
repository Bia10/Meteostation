# Wired Meteostation Architecture & Integration Manual

**Project:** Wired BME680 / FT232H Meteostation  
**Runtime:** .NET 10 / C# 14  
**UI:** RazorSlices, HTML5, CSS3, no JavaScript  
**Deployment targets:** Windows, Linux x64, Linux ARM32, Linux ARM64, Raspberry Pi 3-class hosts  
**Architecture:** local-first, wired, no MQTT, no cloud, no Wi-Fi, no MCU firmware

---

## 1. Core Architecture Decisions

### 1.1 USB-to-I²C Bridge & Hardware Interaction
The system uses FT232H adapters as a USB-to-I²C bridge. The host machine owns acquisition, storage, rules, and UI. There is no MQTT, no Azure IoT Hub, no wireless firmware, and no MCU. The acquisition is handled by a background service polling the sensors sequentially over each bus and concurrently across multiple FT232H adapters.

### 1.2 RazorSlices for Server-Rendered UI
**RazorSlices** is the primary server-rendered UI technology. It replaces the split between legacy Razor Pages and hand-written HTML string builders. This results in:
- ASP.NET Core Minimal APIs
- RazorSlices `.cshtml` templates
- HTML5 + CSS3 (No Client-side JavaScript)
- Native AOT-compatible deployment path (explicitly compiled slice proxies)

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
│    └── health endpoints                                      │
│                                                              │
│  RazorSlices UI                                              │
│    ├── Dashboard.cshtml                                      │
│    ├── Stations.cshtml                                       │
│    ├── StationDetail.cshtml                                  │
│    ├── History.cshtml                                        │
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

### 3.3 Maximum Planned Topology
```text
Host / Raspberry Pi 3
  └── USB hub
        ├── FT232H #1 -> BME680 0x76 + BME680 0x77
        ├── FT232H #2 -> BME680 0x76 + BME680 0x77
        ├── FT232H #3 -> BME680 0x76 + BME680 0x77
        ├── FT232H #4 -> BME680 0x76 + BME680 0x77
        └── FT232H #5 -> BME680 0x76 + BME680 0x77
```
- Maximum Supported Envelope: **5 FT232H adapters × 2 BME680 addresses = 10 BME680 endpoints**.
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
5. **No Per-Sample Disk IO:** Do not write file appends on every single sample; batch or leverage structured logging and SQLite buffering.

---

## 6. Native AOT & Trimming Compliance

The solution is configured to be 100% Native AOT faithful. Build warnings and trim analyzers are enforced globally to prevent runtime exceptions in AOT-compiled binaries.

### 6.1 AOT-Safe Storage
Direct SQL commands using `CsSqlite` are preferred over EF Core. Commands and parameters are prepared once and reused instead of re-instantiated on every transaction.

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
- **Linux ARM (32-bit Pi):** `linux-arm`, using JIT/self-contained output with `-p:PublishAot=false`
