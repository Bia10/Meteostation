using System.Collections.Generic;

namespace MeteoStation.Abstractions.Hardware;

public interface IAdapterHardwareProvider
{
    IReadOnlyList<AdapterIdentity> GetConnectedAdapters();
    IAdapterDevice OpenAdapter(string serial);
}
