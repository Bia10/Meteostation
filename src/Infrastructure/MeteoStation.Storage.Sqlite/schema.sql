CREATE TABLE IF NOT EXISTS weather_readings (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    location TEXT NOT NULL,
    elevation_m REAL NULL,
    adapter_serial TEXT NOT NULL,
    adapter_name TEXT NOT NULL,
    sensor_kind TEXT NOT NULL,
    i2c_address INTEGER NOT NULL,
    observed_at_utc TEXT NOT NULL,
    sample_index INTEGER NOT NULL,
    temperature_c REAL NOT NULL,
    humidity_percent REAL NOT NULL,
    pressure_hpa REAL NOT NULL,
    gas_resistance_ohms REAL NOT NULL,
    dew_point_c REAL NOT NULL,
    absolute_humidity_g_m3 REAL NOT NULL,
    gas_score_percent REAL NOT NULL DEFAULT 0.0,
    pressure_trend_hpa_1h REAL NULL,
    read_duration_ms REAL NOT NULL,
    fields INTEGER NOT NULL,
    is_warmup INTEGER NOT NULL,
    quality TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_weather_readings_station_time
ON weather_readings(station_id, observed_at_utc);

CREATE INDEX IF NOT EXISTS ix_weather_readings_time
ON weather_readings(observed_at_utc);

CREATE TABLE IF NOT EXISTS alert_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    observed_at_utc TEXT NOT NULL,
    severity TEXT NOT NULL,
    rule_name TEXT NOT NULL,
    rule_name_search TEXT NOT NULL DEFAULT '',
    message TEXT NOT NULL,
    message_search TEXT NOT NULL DEFAULT '',
    value REAL NULL,
    threshold REAL NULL
);

CREATE INDEX IF NOT EXISTS ix_alert_events_station_time
ON alert_events(station_id, observed_at_utc);

CREATE INDEX IF NOT EXISTS ix_alert_events_time
ON alert_events(observed_at_utc);

CREATE TABLE IF NOT EXISTS sensor_status (
    station_id TEXT PRIMARY KEY,
    adapter_serial TEXT NOT NULL,
    i2c_address INTEGER NOT NULL,
    last_seen_utc TEXT NULL,
    last_success_utc TEXT NULL,
    last_error_utc TEXT NULL,
    last_error TEXT NULL,
    consecutive_failures INTEGER NOT NULL,
    state TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS failure_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    adapter_serial TEXT NOT NULL,
    adapter_serial_search TEXT NOT NULL DEFAULT '',
    i2c_address INTEGER NOT NULL,
    observed_at_utc TEXT NOT NULL,
    state TEXT NOT NULL,
    category TEXT NOT NULL,
    category_search TEXT NOT NULL DEFAULT '',
    message TEXT NOT NULL,
    message_search TEXT NOT NULL DEFAULT '',
    consecutive_failures INTEGER NOT NULL,
    last_success_utc TEXT NULL
);

CREATE INDEX IF NOT EXISTS ix_failure_events_station_time
ON failure_events(station_id, observed_at_utc);

CREATE INDEX IF NOT EXISTS ix_failure_events_time
ON failure_events(observed_at_utc);

CREATE TABLE IF NOT EXISTS app_settings (
    key TEXT PRIMARY KEY,
    value_json TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
