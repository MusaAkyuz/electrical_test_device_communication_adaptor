using System.Threading;
using System.Threading.Tasks;

namespace Electrical_Test_Device_Communication_Dll.Abstractions
{
    /// <summary>
    /// Adaptörlerin doğrudan System.IO.Ports.SerialPort'a değil bu soyutlamaya bağımlı
    /// olmasını sağlar; böylece birim testlerinde FakeTransport ile cihaz bağlamadan
    /// parse mantığı doğrulanabilir.
    /// </summary>
    public interface ITransport
    {
        bool IsOpen { get; }

        Task OpenAsync(CancellationToken ct = default);
        Task CloseAsync(CancellationToken ct = default);

        Task WriteAsync(string data, CancellationToken ct = default);
        Task<string> ReadAsync(CancellationToken ct = default);

        /// <summary>
        /// OMNIA gibi ACK(0x06)/NAK(0x15) tabanlı handshake kullanan cihazlar için
        /// tek bir ham baytı okur. Satır tabanlı ReadAsync bu amaç için uygun değildir.
        /// </summary>
        Task<int> ReadByteAsync(CancellationToken ct = default);
    }
}
