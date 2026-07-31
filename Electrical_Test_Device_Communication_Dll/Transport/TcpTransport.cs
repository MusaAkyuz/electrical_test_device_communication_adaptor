using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Models;

namespace Electrical_Test_Device_Communication_Dll.Transport
{
    /// <summary>
    /// Ethernet (TCP soket) tabanlı ITransport implementasyonu.
    ///
    /// Adaptörler protokolü (komut seti, parse, handshake), transport ise kanalı temsil
    /// eder; bu yüzden OMNIA'yı Ethernet üzerinden sürmek için adaptörde hiçbir değişiklik
    /// gerekmez, yalnızca bu transport kullanılır.
    ///
    /// Satır sonu olarak NL (0x0A) beklenir — bu hem OMNIA'nın hem AN16'nın yanıt
    /// terminatörüdür. Varsa satır sonundaki CR, SerialPortTransport ile aynı davranış
    /// için kırpılmaz; ayrıştırma adaptörlerde Trim ile yapılır.
    /// </summary>
    public class TcpTransport : ITransport, IDisposable
    {
        private const byte LineFeed = 0x0A;

        private readonly TcpConnectionOptions _options;
        private TcpClient _client;
        private NetworkStream _stream;

        public TcpTransport(TcpConnectionOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));

            if (string.IsNullOrWhiteSpace(_options.Host))
            {
                throw new ArgumentException("Host belirtilmeli.", nameof(options));
            }
        }

        public bool IsOpen => _client != null && _client.Connected;

        public async Task OpenAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            _client = new TcpClient();

            try
            {
                var connectTask = _client.ConnectAsync(_options.Host, _options.Port);
                var timeoutTask = Task.Delay(_options.ConnectTimeout, ct);

                if (await Task.WhenAny(connectTask, timeoutTask).ConfigureAwait(false) != connectTask)
                {
                    ct.ThrowIfCancellationRequested();
                    throw new DeviceCommunicationException(
                        $"Cihaza bağlanılamadı: {_options.Host}:{_options.Port} " +
                        $"({_options.ConnectTimeout.TotalSeconds:0} sn içinde yanıt yok).");
                }

                // Bağlantı sırasında oluşan hatanın asıl istisnasını görünür kılar.
                await connectTask.ConfigureAwait(false);

                _stream = _client.GetStream();
                _stream.ReadTimeout = (int)_options.Timeout.TotalMilliseconds;
                _stream.WriteTimeout = (int)_options.Timeout.TotalMilliseconds;
            }
            catch (DeviceCommunicationException)
            {
                throw;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException(
                    $"Cihaza bağlanılamadı: {_options.Host}:{_options.Port}", ex);
            }
        }

        public Task CloseAsync(CancellationToken ct = default)
        {
            _stream?.Dispose();
            _stream = null;

            _client?.Close();
            _client = null;

            return Task.CompletedTask;
        }

        public async Task WriteAsync(string data, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            EnsureOpen();

            try
            {
                var bytes = Encoding.ASCII.GetBytes(data);
                await _stream.WriteAsync(bytes, 0, bytes.Length, ct).ConfigureAwait(false);
                await _stream.FlushAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException("Cihaza veri yazılırken hata oluştu.", ex);
            }
        }

        public async Task<string> ReadAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            EnsureOpen();

            var stream = _stream;

            return await Task.Run(() =>
            {
                var buffer = new List<byte>();

                while (true)
                {
                    int value;

                    try
                    {
                        value = stream.ReadByte();
                    }
                    catch (Exception ex)
                    {
                        throw new DeviceCommunicationException(
                            "Cihazdan yanıt beklenirken zaman aşımına uğrandı veya bağlantı hatası oluştu.", ex);
                    }

                    if (value == -1)
                    {
                        throw new DeviceCommunicationException(
                            "Bağlantı cihaz tarafından kapatıldı.",
                            Encoding.ASCII.GetString(buffer.ToArray()));
                    }

                    if (value == LineFeed)
                    {
                        return Encoding.ASCII.GetString(buffer.ToArray());
                    }

                    buffer.Add((byte)value);
                }
            }, ct).ConfigureAwait(false);
        }

        public async Task<int> ReadByteAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            EnsureOpen();

            var stream = _stream;

            return await Task.Run(() =>
            {
                int value;

                try
                {
                    value = stream.ReadByte();
                }
                catch (Exception ex)
                {
                    throw new DeviceCommunicationException(
                        "Cihazdan handshake baytı beklenirken zaman aşımına uğrandı veya bağlantı hatası oluştu.", ex);
                }

                if (value == -1)
                {
                    throw new DeviceCommunicationException("Bağlantı cihaz tarafından kapatıldı.");
                }

                return value;
            }, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Bekleyen okunmamış veriyi atar. TCP bağlantısı kalıcı olduğu için, seri porttaki
        /// ile aynı kayma sorunu burada da geçerlidir: temizlenmezse okuma her zaman en eski
        /// veriyi döndürür ve yanıtlar kalıcı olarak komutların gerisinde kalır.
        /// </summary>
        public Task DiscardInputAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            if (_stream == null)
            {
                return Task.CompletedTask;
            }

            try
            {
                var scratch = new byte[1024];

                while (_stream.DataAvailable)
                {
                    var read = _stream.Read(scratch, 0, scratch.Length);
                    if (read <= 0)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException("Giriş tamponu boşaltılırken hata oluştu.", ex);
            }

            return Task.CompletedTask;
        }

        private void EnsureOpen()
        {
            if (_stream == null || _client == null || !_client.Connected)
            {
                throw new DeviceCommunicationException("TCP bağlantısı açık değil.");
            }
        }

        public void Dispose()
        {
            _stream?.Dispose();
            _client?.Dispose();
            _stream = null;
            _client = null;
        }
    }
}
