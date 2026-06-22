namespace MeteoStation.Configuration;

public sealed class MeteoStationPathContext(string contentRootPath, string dataRootPath)
{
    public string ContentRootPath { get; } = Path.GetFullPath(contentRootPath);

    public string DataRootPath { get; } = Path.GetFullPath(dataRootPath);
}
