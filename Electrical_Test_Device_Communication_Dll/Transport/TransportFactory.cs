using System;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Models;

namespace Electrical_Test_Device_Communication_Dll.Transport
{
    /// <summary>
    /// Verilen bağlantı ayarlarının tipine göre uygun taşıma katmanını üretir.
    /// Adaptörler protokolden, transport ise kanaldan sorumlu olduğu için aynı adaptör
    /// hem RS232 hem Ethernet üzerinden değişiklik gerektirmeden çalışır.
    /// </summary>
    public static class TransportFactory
    {
        public static ITransport Create(DeviceConnectionOptions options)
        {
            switch (options)
            {
                case null:
                    throw new ArgumentNullException(nameof(options));
                case SerialConnectionOptions serial:
                    return new SerialPortTransport(serial);
                case TcpConnectionOptions tcp:
                    return new TcpTransport(tcp);
                default:
                    throw new NotSupportedException(
                        $"Desteklenmeyen bağlantı ayarı tipi: {options.GetType().Name}");
            }
        }
    }
}
