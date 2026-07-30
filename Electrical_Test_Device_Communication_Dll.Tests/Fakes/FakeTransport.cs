using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Abstractions;

namespace Electrical_Test_Device_Communication_Dll.Tests.Fakes
{
    /// <summary>
    /// Gerçek cihaza bağlanmadan adaptörlerin parse/handshake mantığını doğrulamak için
    /// kullanılan ITransport sahtesi. Satır ve bayt yanıtları önceden kuyruğa eklenir;
    /// adaptörün gönderdiği ham komutlar <see cref="WrittenData"/> içinde toplanır.
    /// </summary>
    public class FakeTransport : ITransport
    {
        private readonly Queue<string> _lineResponses = new Queue<string>();
        private readonly Queue<int> _byteResponses = new Queue<int>();

        public List<string> WrittenData { get; } = new List<string>();

        public bool IsOpen { get; private set; }

        public void EnqueueLine(string response) => _lineResponses.Enqueue(response);

        public void EnqueueByte(int value) => _byteResponses.Enqueue(value);

        public Task OpenAsync(CancellationToken ct = default)
        {
            IsOpen = true;
            return Task.CompletedTask;
        }

        public Task CloseAsync(CancellationToken ct = default)
        {
            IsOpen = false;
            return Task.CompletedTask;
        }

        public Task WriteAsync(string data, CancellationToken ct = default)
        {
            WrittenData.Add(data);
            return Task.CompletedTask;
        }

        public Task<string> ReadAsync(CancellationToken ct = default)
        {
            if (_lineResponses.Count == 0)
            {
                throw new InvalidOperationException("FakeTransport: kuyrukta okunacak satır yanıtı yok.");
            }

            return Task.FromResult(_lineResponses.Dequeue());
        }

        public Task<int> ReadByteAsync(CancellationToken ct = default)
        {
            if (_byteResponses.Count == 0)
            {
                throw new InvalidOperationException("FakeTransport: kuyrukta okunacak bayt yanıtı yok.");
            }

            return Task.FromResult(_byteResponses.Dequeue());
        }
    }
}
