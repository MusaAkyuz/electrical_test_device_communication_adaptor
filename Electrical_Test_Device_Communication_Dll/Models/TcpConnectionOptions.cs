using System;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// Ethernet (TCP soket) üzerinden bağlantı ayarları. Şu an yalnızca OMNIA/OMNIA II
    /// için geçerlidir — bkz. aşağıdaki AN16 notu.
    ///
    /// OMNIA/OMNIA II: Ethernet Card opsiyonu (Opsiyon 09) takılıysa desteklenir.
    /// Kılavuz: "The Ethernet interface provides all of the function control of the
    /// standard RS-232 interface" — yani komut seti ve ACK/NAK handshake birebir aynıdır,
    /// yalnızca taşıma katmanı değişir. Kartın TCP kaynak port numarası 10001'dir.
    ///
    /// AN16: KULLANILAMAZ — sahada denendi, çalışmadı. Cihazın "TCP" menüsündeki tek
    /// alan seti "TCP Server IP Address" / "TCP Server Port"; bu isimlendirme (kendi
    /// IP'si değil, bağlanılacak bir sunucunun adresinin istenmesi) cihazın burada TCP
    /// CLIENT olarak davrandığını gösteriyor — gelen bağlantı kabul eden bir server
    /// açmıyor (OMNIA'nın kendi kimliğini soran "Device IP Address" alanının tam
    /// tersi bir tasarım). Doğrulama: cihaza ağ üzerinden ping dahi atılamadı. Bu,
    /// kılavuzdaki "LAN'ın tek belgelenmiş işlevi MES entegrasyonudur" bulgusuyla
    /// tutarlı — muhtemelen cihaz bir MES sunucusuna dışa doğru bağlanıyor, gelen
    /// bağlantı dinlemiyor. AN16 ile haberleşme için tek yol RS232'dir
    /// (<see cref="SerialConnectionOptions"/>).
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
