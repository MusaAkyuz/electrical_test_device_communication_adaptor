using System;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// Ethernet (TCP soket) üzerinden bağlantı ayarları.
    ///
    /// OMNIA/OMNIA II: Ethernet Card opsiyonu (Opsiyon 09) takılıysa desteklenir.
    /// Kılavuz: "The Ethernet interface provides all of the function control of the
    /// standard RS-232 interface" — yani komut seti ve ACK/NAK handshake birebir aynıdır,
    /// yalnızca taşıma katmanı değişir. Kartın TCP kaynak port numarası 10001'dir.
    ///
    /// AN16: Cihazın arka panelinde LAN konnektörü bulunsa da kullanıcı kılavuzunda
    /// LAN üzerinden komut protokolü TANIMLANMAMIŞTIR (teknik özellik tablosunda
    /// haberleşme portu "RS232, opsiyonel RS485/GPIB" olarak geçer; LAN'ın kılavuzda
    /// belirtilen tek işlevi MES entegrasyonudur). Bu tip AN16 ile kullanılırsa
    /// cihazın LAN portunun şeffaf bir seri köprü gibi davrandığı varsayılmış olur;
    /// bu varsayım kılavuzdan doğrulanamaz, sahada denenmelidir.
    /// </summary>
    public class TcpConnectionOptions : DeviceConnectionOptions
    {
        /// <summary>Cihazın IP adresi veya host adı.</summary>
        public string Host { get; set; }

        /// <summary>OMNIA Ethernet Card için varsayılan TCP portu 10001'dir.</summary>
        public int Port { get; set; } = 10001;

        /// <summary>
        /// Bağlantı kurma zaman aşımı. Okuma zaman aşımından (<see cref="DeviceConnectionOptions.Timeout"/>)
        /// ayrıdır: erişilemeyen bir IP'de TCP el sıkışması, veri okumaktan farklı sürede başarısız olur.
        /// </summary>
        public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);
    }
}
