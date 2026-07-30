using System;
using System.IO.Ports;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// Bağlantı ayarlarının kaynağı (appsettings.json, app.config, hardcoded, ...)
    /// çağıran tarafın sorumluluğundadır; kütüphane sadece bu POCO'yu kabul eder.
    /// </summary>
    public class DeviceConnectionOptions
    {
        public string PortName { get; set; }
        public int BaudRate { get; set; } = 9600;
        public int DataBits { get; set; } = 8;
        public StopBits StopBits { get; set; } = StopBits.One;
        public Parity Parity { get; set; } = Parity.None;
        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);
        public HandshakeMode Handshake { get; set; } = HandshakeMode.None;
    }
}
