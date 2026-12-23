using System.IO.Ports;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// RS232 (opsiyonel RS485) üzerinden bağlantı ayarları.
    /// AN16 varsayılan baudrate 38400'dür (9600/19200/38400 seçilebilir);
    /// OMNIA ise sabit 9600/8/1/parity yok kullanır.
    /// </summary>
    public class SerialConnectionOptions : DeviceConnectionOptions
    {
        public string PortName { get; set; }
        public int BaudRate { get; set; } = 9600;
        public int DataBits { get; set; } = 8;
        public StopBits StopBits { get; set; } = StopBits.One;
        public Parity Parity { get; set; } = Parity.None;
    }
}
