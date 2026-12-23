using System;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// Bağlantı ayarlarının taşıma katmanından bağımsız ortak tabanı. Ayarların kaynağı
    /// (appsettings.json, app.config, hardcoded, ...) çağıran tarafın sorumluluğundadır;
    /// kütüphane sadece bu POCO'yu kabul eder.
    ///
    /// Somut tipler: <see cref="SerialConnectionOptions"/> (RS232/RS485) ve
    /// <see cref="TcpConnectionOptions"/> (Ethernet). Hangi taşıma katmanının
    /// kullanılacağı, verilen nesnenin tipinden belirlenir.
    /// </summary>
    public abstract class DeviceConnectionOptions
    {
        /// <summary>Tek bir okuma işleminin zaman aşımı.</summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

        public HandshakeMode Handshake { get; set; } = HandshakeMode.None;
    }
}
