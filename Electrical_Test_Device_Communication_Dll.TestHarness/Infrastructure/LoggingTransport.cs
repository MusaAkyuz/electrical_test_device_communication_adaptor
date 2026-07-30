using System;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Abstractions;

namespace Electrical_Test_Device_Communication_Dll.TestHarness.Infrastructure
{
    public enum TrafficDirection
    {
        Sent,
        Received,
        Info
    }

    /// <summary>
    /// Gerçek transport'u sarmalayıp üzerinden geçen tüm trafiği dışarıya bildirir.
    /// Böylece adaptörlerin kendi içinde gönderdiği komutlar ve okuduğu yanıtlar
    /// (ACK/NAK handshake baytları dahil) arayüzde izlenebilir.
    /// </summary>
    public sealed class LoggingTransport : ITransport, IDisposable
    {
        private readonly ITransport _inner;
        private readonly Action<TrafficDirection, string> _onTraffic;

        public LoggingTransport(ITransport inner, Action<TrafficDirection, string> onTraffic)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _onTraffic = onTraffic ?? throw new ArgumentNullException(nameof(onTraffic));
        }

        public bool IsOpen => _inner.IsOpen;

        public async Task OpenAsync(CancellationToken ct = default)
        {
            await _inner.OpenAsync(ct).ConfigureAwait(false);
            _onTraffic(TrafficDirection.Info, "Port açıldı.");
        }

        public async Task CloseAsync(CancellationToken ct = default)
        {
            await _inner.CloseAsync(ct).ConfigureAwait(false);
            _onTraffic(TrafficDirection.Info, "Port kapatıldı.");
        }

        public async Task WriteAsync(string data, CancellationToken ct = default)
        {
            _onTraffic(TrafficDirection.Sent, Escape(data));
            await _inner.WriteAsync(data, ct).ConfigureAwait(false);
        }

        public async Task<string> ReadAsync(CancellationToken ct = default)
        {
            var response = await _inner.ReadAsync(ct).ConfigureAwait(false);
            _onTraffic(TrafficDirection.Received, Escape(response));
            return response;
        }

        public async Task DiscardInputAsync(CancellationToken ct = default)
        {
            await _inner.DiscardInputAsync(ct).ConfigureAwait(false);
            _onTraffic(TrafficDirection.Info, "Giriş tamponu boşaltıldı.");
        }

        public async Task<int> ReadByteAsync(CancellationToken ct = default)
        {
            var value = await _inner.ReadByteAsync(ct).ConfigureAwait(false);
            _onTraffic(TrafficDirection.Received, DescribeByte(value));
            return value;
        }

        private static string DescribeByte(int value)
        {
            switch (value)
            {
                case 0x06:
                    return "[ACK 0x06]";
                case 0x15:
                    return "[NAK 0x15]";
                default:
                    return $"[0x{value:X2}]";
            }
        }

        /// <summary>
        /// Terminatörlerin log'da görünür olması için kontrol karakterlerini kaçırır.
        /// </summary>
        private static string Escape(string data)
        {
            if (data == null)
            {
                return "<null>";
            }

            return data.Replace("\r", "\\r").Replace("\n", "\\n");
        }

        public void Dispose()
        {
            if (_inner is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
