using System;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Adapters;
using Microsoft.Extensions.Logging;

namespace Electrical_Test_Device_Communication_Dll.Factory
{
    /// <summary>
    /// Üst katmanın hangi adaptör sınıfını kullandığını bilmesine gerek bırakmadan
    /// cihaz markasına göre doğru IDeviceAdapter implementasyonunu üretir.
    /// </summary>
    public static class DeviceAdapterFactory
    {
        public static IDeviceAdapter Create(DeviceBrand brand, ILoggerFactory loggerFactory = null)
        {
            switch (brand)
            {
                case DeviceBrand.Ainuo:
                    return new AinuoAdapter(logger: loggerFactory?.CreateLogger<AinuoAdapter>());
                case DeviceBrand.Omnia:
                    return new OmniaAdapter(logger: loggerFactory?.CreateLogger<OmniaAdapter>());
                default:
                    throw new NotSupportedException($"Desteklenmeyen cihaz: {brand}");
            }
        }
    }
}
