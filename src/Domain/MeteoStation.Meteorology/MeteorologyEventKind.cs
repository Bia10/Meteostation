namespace MeteoStation.Meteorology;

public enum MeteorologyEventKind : byte
{
    RapidHumidityRise,
    RapidDrying,
    GasLoadSpike,
    VentilationPulse,
    RapidPressureChange,
    RelativeAltitudeShift,
    WeatherShift,
    HumanPresenceSignal,
    CookingOrCleaningSignal,
    DoorOrWindowOpening,
    HvacCycleSignal,
    ShowerOrHumidifierSignal,
    DehumidifierOrAcSignal,
    RainNearbySignal,
    SensorEnclosureIssue,
}
