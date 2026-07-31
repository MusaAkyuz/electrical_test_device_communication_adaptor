using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Adapters;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Models;
using Electrical_Test_Device_Communication_Dll.Transport;
using Xunit;

namespace Electrical_Test_Device_Communication_Dll.Tests
{
    /// <summary>
    /// TcpTransport'u loopback üzerinde çalışan sahte bir cihaz sunucusuna karşı doğrular.
    /// Bu testler gerçek soket kullanır (FakeTransport değil), böylece satır çerçeveleme,
    /// ACK baytı okuma ve tampon boşaltma davranışı taşıma katmanının kendisinde sınanır.
    /// </summary>
    public class TcpTransportTests
    {
        private static TcpConnectionOptions OptionsFor(int port) => new TcpConnectionOptions
        {
            Host = "127.0.0.1",
            Port = port,
            Timeout = TimeSpan.FromSeconds(5),
            ConnectTimeout = TimeSpan.FromSeconds(5)
        };

        [Fact]
        public async Task WriteAndRead_SendsCommandAndReadsLineTerminatedByNewLine()
        {
            using (var server = new FakeTcpDevice())
            {
                server.Respond("TD?", "TD? 4,0.0A,1;1");
                using (var transport = new TcpTransport(OptionsFor(server.Port)))
                {
                    await transport.OpenAsync();
                    await transport.WriteAsync("TD?\n");

                    var response = await transport.ReadAsync();

                    Assert.Equal("TD? 4,0.0A,1;1", response);
                    Assert.Contains("TD?", server.ReceivedCommands);
                }
            }
        }

        [Fact]
        public async Task ReadByteAsync_ReadsSingleHandshakeByte()
        {
            using (var server = new FakeTcpDevice())
            {
                server.Respond("TEST", null, ackByte: 0x06);
                using (var transport = new TcpTransport(OptionsFor(server.Port)))
                {
                    await transport.OpenAsync();
                    await transport.WriteAsync("TEST\n");

                    var value = await transport.ReadByteAsync();

                    Assert.Equal(0x06, value);
                }
            }
        }

        /// <summary>
        /// Tamponda bekleyen veri atılmalı; sunucu gerçek yanıtı ancak boşaltmadan sonra
        /// gelen komuta karşılık gönderdiği için okunan satır kesin olarak yeni olandır.
        /// </summary>
        [Fact]
        public async Task DiscardInputAsync_DropsPendingData()
        {
            using (var server = new FakeTcpDevice())
            {
                server.SendOnConnect("ESKI-VERI");
                server.Respond("TD?", "TD? 4,0.0A,1;1");

                using (var transport = new TcpTransport(OptionsFor(server.Port)))
                {
                    await transport.OpenAsync();

                    // Bağlantı anında gönderilen artık verinin ulaşması için kısa bekleme.
                    await Task.Delay(250);
                    await transport.DiscardInputAsync();

                    await transport.WriteAsync("TD?\n");
                    var response = await transport.ReadAsync();

                    Assert.Equal("TD? 4,0.0A,1;1", response);
                }
            }
        }

        [Fact]
        public async Task OpenAsync_UnreachableHost_ThrowsDeviceCommunicationException()
        {
            var options = new TcpConnectionOptions
            {
                Host = "127.0.0.1",
                Port = 1,                                   // dinleyen yok
                ConnectTimeout = TimeSpan.FromSeconds(2),
                Timeout = TimeSpan.FromSeconds(2)
            };

            using (var transport = new TcpTransport(options))
            {
                await Assert.ThrowsAsync<DeviceCommunicationException>(() => transport.OpenAsync());
            }
        }

        /// <summary>
        /// Asıl kazanım: OmniaAdapter'da tek satır değişiklik yapmadan, yalnızca taşıma
        /// katmanı değiştirilerek Ethernet üzerinden çalışması. Kılavuz: "The Ethernet
        /// interface provides all of the function control of the standard RS-232 interface".
        /// </summary>
        [Fact]
        public async Task OmniaAdapter_WorksOverTcpWithoutAdapterChanges()
        {
            using (var server = new FakeTcpDevice())
            {
                server.Respond("ST?", "2", ackByte: 0x06);
                server.Respond("RD 1?", "01,ACW,Pass,1.24,1.000,0.900,1.0", ackByte: 0x06);
                server.Respond("RD 2?", "02,DCW,HI-Limit,2.10,5000,0,2.0", ackByte: 0x06);

                using (var adapter = new OmniaAdapter())
                {
                    await adapter.ConnectAsync(OptionsFor(server.Port));

                    var results = await adapter.ReadAllResultsAsync();

                    Assert.Equal(2, results.Steps.Count);
                    Assert.Equal(TestType.Acw, results.Steps[0].TestType);
                    Assert.Equal(TestStatus.Pass, results.Steps[0].Status);
                    Assert.Equal(TestType.Dcw, results.Steps[1].TestType);
                    Assert.Equal(TestStatus.FailUpper, results.Steps[1].Status);
                }
            }
        }

        [Fact]
        public async Task AdapterOverTcp_TargetsConfiguredEndpoint()
        {
            using (var server = new FakeTcpDevice())
            {
                server.Respond("*IDN?", "ARI,OMNIA,12345,3.18", ackByte: 0x06);

                using (var adapter = new OmniaAdapter())
                {
                    await adapter.ConnectAsync(OptionsFor(server.Port));

                    var status = await adapter.GetStatusAsync();

                    Assert.True(status.IsConnected);
                    Assert.Equal("ARI,OMNIA,12345,3.18", status.DeviceIdentity);
                }
            }
        }

        /// <summary>
        /// Komut satırı okuyup önceden tanımlanmış yanıtı (varsa önce ACK baytını) gönderen
        /// asgari TCP sunucusu.
        /// </summary>
        private sealed class FakeTcpDevice : IDisposable
        {
            private readonly TcpListener _listener;
            private readonly Dictionary<string, ScriptedResponse> _responses =
                new Dictionary<string, ScriptedResponse>(StringComparer.OrdinalIgnoreCase);
            private readonly CancellationTokenSource _cts = new CancellationTokenSource();
            private string _onConnect;

            public FakeTcpDevice()
            {
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start();
                Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _ = Task.Run(RunAsync);
            }

            public int Port { get; }

            public List<string> ReceivedCommands { get; } = new List<string>();

            public void Respond(string command, string response, int? ackByte = null)
            {
                _responses[command] = new ScriptedResponse(response, ackByte);
            }

            /// <summary>Bağlantı kurulur kurulmaz gönderilecek artık veri.</summary>
            public void SendOnConnect(string line) => _onConnect = line;

            private async Task RunAsync()
            {
                try
                {
                    using (var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false))
                    using (var stream = client.GetStream())
                    {
                        if (_onConnect != null)
                        {
                            await WriteLineAsync(stream, _onConnect).ConfigureAwait(false);
                        }

                        var buffer = new List<byte>();

                        while (!_cts.IsCancellationRequested)
                        {
                            var value = stream.ReadByte();
                            if (value == -1)
                            {
                                return;
                            }

                            if (value != '\n')
                            {
                                if (value != '\r')
                                {
                                    buffer.Add((byte)value);
                                }

                                continue;
                            }

                            var command = Encoding.ASCII.GetString(buffer.ToArray()).Trim();
                            buffer.Clear();
                            ReceivedCommands.Add(command);

                            if (!_responses.TryGetValue(command, out var scripted))
                            {
                                await stream.WriteAsync(new[] { (byte)0x15 }, 0, 1).ConfigureAwait(false);
                                continue;
                            }

                            if (scripted.AckByte.HasValue)
                            {
                                await stream.WriteAsync(new[] { (byte)scripted.AckByte.Value }, 0, 1)
                                    .ConfigureAwait(false);
                            }

                            if (scripted.Response != null)
                            {
                                await WriteLineAsync(stream, scripted.Response).ConfigureAwait(false);
                            }
                        }
                    }
                }
                catch
                {
                    // Test bitiminde soket kapanır; sunucu tarafındaki hatalar testi ilgilendirmez.
                }
            }

            private static async Task WriteLineAsync(NetworkStream stream, string line)
            {
                var bytes = Encoding.ASCII.GetBytes(line + "\n");
                await stream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
            }

            public void Dispose()
            {
                _cts.Cancel();
                _listener.Stop();
                _cts.Dispose();
            }

            private readonly struct ScriptedResponse
            {
                public ScriptedResponse(string response, int? ackByte)
                {
                    Response = response;
                    AckByte = ackByte;
                }

                public string Response { get; }

                public int? AckByte { get; }
            }
        }
    }
}
