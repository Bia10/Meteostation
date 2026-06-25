namespace MeteoStation.Configuration;

public sealed class MeteoStationOptions
{
    public StorageOptions Storage { get; set; } = new();
    public AcquisitionOptions Acquisition { get; set; } = new();
    public RuleOptions Rules { get; set; } = new();
    public UiOptions Ui { get; set; } = new();
    public SecurityOptions Security { get; set; } = new();
    public AdapterOptions[] Adapters { get; set; } = [];
}
