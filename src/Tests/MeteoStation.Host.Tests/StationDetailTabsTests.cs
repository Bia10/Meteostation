using MeteoStation.Host.Queries;

namespace MeteoStation.Host.Tests;

public class StationDetailTabsTests
{
    [Test]
    [Arguments(StationDetailTabs.Details, true)]
    [Arguments(StationDetailTabs.Moisture, true)]
    [Arguments(StationDetailTabs.Charts, false)]
    [Arguments(StationDetailTabs.Atmosphere, false)]
    [Arguments(StationDetailTabs.Air, false)]
    [Arguments(StationDetailTabs.Analytics, false)]
    public async Task SupportsReadingTriggeredRefresh_ShouldOnlyEnableCheapTabs(string tab, bool expected)
    {
        await Assert.That(StationDetailTabs.SupportsReadingTriggeredRefresh(tab)).IsEqualTo(expected);
    }
}
