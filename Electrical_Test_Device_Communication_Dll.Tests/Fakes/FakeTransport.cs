using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Exceptions;

namespace Electrical_Test_Device_Communication_Dll.Tests.Fakes
{
    /// <summary>
    /// Gerçek cihaza bağlanmadan adaptörlerin parse/handshake mantığını doğrulamak için
    /// kullanılan ITransport sahtesi. Satır ve bayt yanıtları önceden kuyruğa eklenir;
    /// adaptörün gönderdiği ham komutlar <see cref="WrittenData"/> içinde toplanır.
    ///
    /// Tampon davranışı gerçek seri portu taklit eder:
    /// - <see cref="EnqueueStaleLine"/> ile eklenen satırlar "sorgu gönderilmeden önce
    ///   tamponda bekleyen artık veri"yi temsil eder ve <see cref="DiscardInputAsync"/>
    ///   çağrıldığında silinir.
    /// - <see cref="EnqueueLine"/> ile eklenenler tampon boşaltmadan sonra gelen veriyi
    ///   temsil eder, drain'den etkilenmez.
    /// - Kuyruk boşken okuma, gerçek donanımdaki gibi zaman aşımı davranışı gösterir ve
    ///   <see cref="DeviceCommunicationException"/> fırlatır.
    /// </summary>
    public class FakeTransport : ITransport
    {
        private readonly List<QueuedLine> _lineResponses = new List<QueuedLine>();
        private readonly Queue<int> _byteResponses = new Queue<int>();

        public List<string> WrittenData { get; } = new List<string>();

        public int DiscardInputCallCount { get; private set; }

        public bool IsOpen { get; private set; }

        public void EnqueueLine(string response) => _lineResponses.Add(new QueuedLine(response, false));

        /// <summary>
        /// Sorgu gönderilmeden önce tamponda birikmiş artık satır (örn. önceki testin
        /// otomatik upload mesajı). Tampon boşaltıldığında kaybolmalıdır.
        /// </summary>
        public void EnqueueStaleLine(string response) => _lineResponses.Add(new QueuedLine(response, true));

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
                throw new DeviceCommunicationException("Cihazdan yanıt beklenirken zaman aşımına uğrandı.");
            }

            var next = _lineResponses[0];
            _lineResponses.RemoveAt(0);
            return Task.FromResult(next.Text);
        }

        public Task<int> ReadByteAsync(CancellationToken ct = default)
        {
            if (_byteResponses.Count == 0)
            {
                throw new DeviceCommunicationException("Cihazdan handshake baytı beklenirken zaman aşımına uğrandı.");
            }

            return Task.FromResult(_byteResponses.Dequeue());
        }

        public Task DiscardInputAsync(CancellationToken ct = default)
        {
            DiscardInputCallCount++;
            _lineResponses.RemoveAll(line => line.IsStale);
            return Task.CompletedTask;
        }

        private readonly struct QueuedLine
        {
            public QueuedLine(string text, bool isStale)
            {
                Text = text;
                IsStale = isStale;
            }

            public string Text { get; }

            public bool IsStale { get; }
        }
    }
}
