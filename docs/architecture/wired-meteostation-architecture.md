# Wired Meteostation Architecture

This solution uses FT232H as a USB-to-I²C bridge. The host owns acquisition, storage, rules, and UI. There is no MQTT, no Azure IoT Hub, no wireless firmware, and no MCU.

Primary runtime: ASP.NET Core Minimal APIs + RazorSlices + BackgroundService acquisition + SQLite.
