using System;
using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Models;

namespace Electrical_Test_Device_Communication_Dll.Transport
{
    /// <summary>
    /// System.IO.Ports.SerialPort tabanlı gerçek ortam ITransport implementasyonu.
    /// </summary>
    public class SerialPortTransport : ITransport, IDisposable
    {
        private readonly SerialConnectionOptions _options;
        private readonly SerialPort _serialPort;

        public SerialPortTransport(SerialConnectionOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));

            _serialPort = new SerialPort(
                _options.PortName,
                _options.BaudRate,
                _options.Parity,
                _options.DataBits,
                _options.StopBits)
            {
                ReadTimeout = (int)_options.Timeout.TotalMilliseconds,
                WriteTimeout = (int)_options.Timeout.TotalMilliseconds,
                NewLine = "\n"
            };
        }

        public bool IsOpen => _serialPort.IsOpen;

        public Task OpenAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                _serialPort.Open();
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException($"Seri port açılamadı: {_options.PortName}", ex);
            }

            return Task.CompletedTask;
        }

        public Task CloseAsync(CancellationToken ct = default)
        {
            if (_serialPort.IsOpen)
            {
                _serialPort.Close();
            }

            return Task.CompletedTask;
        }

        public async Task WriteAsync(string data, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var bytes = System.Text.Encoding.ASCII.GetBytes(data);
                using (ct.Register(() => { try { _serialPort.DiscardOutBuffer(); } catch { /* port kapanmış olabilir */ } }))
                {
                    await Task.Run(() => _serialPort.Write(bytes, 0, bytes.Length), ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException("Cihaza veri yazılırken hata oluştu.", ex);
            }
        }

        public async Task<string> ReadAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                using (ct.Register(() => { try { _serialPort.DiscardInBuffer(); } catch { /* port kapanmış olabilir */ } }))
                {
                    return await Task.Run(() => _serialPort.ReadLine(), ct).ConfigureAwait(false);
                }
            }
            catch (TimeoutException ex)
            {
                throw new DeviceCommunicationException("Cihazdan yanıt beklenirken zaman aşımına uğrandı.", ex);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException("Cihazdan veri okunurken hata oluştu.", ex);
            }
        }

        public Task DiscardInputAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                if (_serialPort.IsOpen)
                {
                    _serialPort.DiscardInBuffer();
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException("Giriş tamponu boşaltılırken hata oluştu.", ex);
            }

            return Task.CompletedTask;
        }

        public async Task<int> ReadByteAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                using (ct.Register(() => { try { _serialPort.DiscardInBuffer(); } catch { /* port kapanmış olabilir */ } }))
                {
                    return await Task.Run(() => _serialPort.ReadByte(), ct).ConfigureAwait(false);
                }
            }
            catch (TimeoutException ex)
            {
                throw new DeviceCommunicationException("Cihazdan handshake baytı beklenirken zaman aşımına uğrandı.", ex);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new DeviceCommunicationException("Cihazdan handshake baytı okunurken hata oluştu.", ex);
            }
        }

        public void Dispose()
        {
            if (_serialPort.IsOpen)
            {
                _serialPort.Close();
            }

            _serialPort.Dispose();
        }
    }
}
