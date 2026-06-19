namespace MeteoStation.Meterology;

public enum MeterologyEventKind : byte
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
