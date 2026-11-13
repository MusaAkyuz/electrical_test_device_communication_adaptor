using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Models;
using Electrical_Test_Device_Communication_Dll.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Electrical_Test_Device_Communication_Dll.Adapters
{
    /// <summary>
    /// Associated Research OMNIA/OMNIA II cihazları için IDeviceAdapter implementasyonu.
    /// Kaynak: OMNIA2 kullanıcı kılavuzu §7.1 (USB/RS-232 Interface), §7.4 (Command List),
    /// §5.5 (Displayed / Error Messages).
    ///
    /// Terminatör: NL (0x0A). Her komut (kontrol veya sorgu) sonrası cihaz ACK(0x06)/
    /// NAK(0x15) döner; sorgu komutlarında ACK'in ardından ayrıca veri satırı gelir.
    /// Native "tüm adımları oku" desteği olmadığından ReadAllResultsAsync, ST? (dosyadaki
    /// toplam adım sayısı — FT? dosya sayısıdır, adım sayısı DEĞİL) ile öğrenilen sayı
    /// kadar RD n? döngüsüyle emüle edilir.
    /// </summary>
    public class OmniaAdapter : IDeviceAdapter
    {
        private const int Ack = 0x06;
        private const int Nak = 0x15;

        // OMNIA TD?/RD? yanıtındaki "test type" alanı sayısal değil, literal string'dir
        // (§7.4.6 örneği: "01,ACW,Pass,1.24,1.000,0.900,1.0"). CONT/RUN/LCT sadece Model
        // 82x6/82x7'de bulunan opsiyonel özelliklerdir.
        private static readonly Dictionary<string, TestType> TestTypeMap = new Dictionary<string, TestType>(StringComparer.OrdinalIgnoreCase)
        {
            ["ACW"] = TestType.Acw,
            ["DCW"] = TestType.Dcw,
            ["IR"] = TestType.Ir,
            ["GND"] = TestType.Ground,
            ["CONT"] = TestType.Continuity,
            ["RUN"] = TestType.FunctionalRun,
            ["LCT"] = TestType.LeakageCurrentTest
        };

        // "status" alanı da literal string'dir (§5.5.1-5.5.3 Test Status/Error Messages).
        private static readonly Dictionary<string, TestStatus> StatusMap = new Dictionary<string, TestStatus>(StringComparer.OrdinalIgnoreCase)
        {
            ["Dwell"] = TestStatus.Dwelling,
            ["Delay"] = TestStatus.Delaying,
            ["Ramp Up"] = TestStatus.RampingUp,
            ["Ramp Down"] = TestStatus.RampingDown,
            ["Pass"] = TestStatus.Pass,
            ["Abort"] = TestStatus.Aborted,
            ["HI-Limit"] = TestStatus.FailUpper,
            ["LO-Limit"] = TestStatus.FailLower,
            ["HI-Lmt T"] = TestStatus.FailUpper,
            ["LO-Lmt T"] = TestStatus.FailLower,
            ["HI-Lmt R"] = TestStatus.FailUpper,
            ["LO-Lmt R"] = TestStatus.FailLower,
            ["CONT-Fail"] = TestStatus.ContinuityFailure,
            ["Arc-Fail"] = TestStatus.ArcFailure,
            ["Short"] = TestStatus.OvercurrentShortCircuit,
            ["Charge-LO"] = TestStatus.ChargeLow,
            ["Breakdown"] = TestStatus.Breakdown,
            ["Interlock Open"] = TestStatus.InterlockOpen,
            ["GND-Fault"] = TestStatus.LeakageProtection,
            ["Out-Error"] = TestStatus.OutputError,
            ["OTP-Fail"] = TestStatus.OverTemperatureProtection,
            ["Volt-HI"] = TestStatus.FailUpper,
            ["Volt-LO"] = TestStatus.FailLower,
            ["Amp-HI"] = TestStatus.FailUpper,
            ["Amp-LO"] = TestStatus.FailLower,
            ["Line-OC"] = TestStatus.OvercurrentShortCircuit,
            ["Watt-HI"] = TestStatus.FailUpper,
            ["Watt-LO"] = TestStatus.FailLower,
            ["PF-HI"] = TestStatus.FailUpper,
            ["PF-LO"] = TestStatus.FailLower,
            ["Leak-HI"] = TestStatus.FailUpper,
            ["Leak-LO"] = TestStatus.FailLower,
            ["Neutral-V"] = TestStatus.NeutralVoltage,
            ["OCP"] = TestStatus.OvercurrentShortCircuit,
            ["A-SHDN"] = TestStatus.AmplifierShutdown,
            ["Fatal Error"] = TestStatus.FatalError
        };

        private readonly ILogger<OmniaAdapter> _logger;
        private readonly bool _ownsTransport;

        // Periyodik sorgu ile operatör komutu aynı anda gönderilirse ACK baytları ve veri
        // satırları karışır. Her komut bu kilit altında sırayla çalışır.
        private readonly SemaphoreSlim _commandLock = new SemaphoreSlim(1, 1);
        private ITransport _transport;
        private bool _isTestRunning;

        public OmniaAdapter(ITransport transport = null, ILogger<OmniaAdapter> logger = null)
        {
            _transport = transport;
            _ownsTransport = transport == null;
            _logger = logger ?? NullLogger<OmniaAdapter>.Instance;
        }

        public async Task ConnectAsync(DeviceConnectionOptions options, CancellationToken ct = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (_transport == null)
            {
                _transport = TransportFactory.Create(options);
            }

            await _transport.OpenAsync(ct).ConfigureAwait(false);
            _logger.LogDebug("OMNIA cihazına bağlanıldı ({Transport}).", options.GetType().Name);
        }

        public async Task DisconnectAsync(CancellationToken ct = default)
        {
            if (_transport != null)
            {
                await _transport.CloseAsync(ct).ConfigureAwait(false);
            }
        }

        public Task StartTestAsync(CancellationToken ct = default)
        {
            return RunExclusiveAsync(async () =>
            {
                await SendCommandWithHandshakeAsync("TEST", ct).ConfigureAwait(false);
                _isTestRunning = true;
            }, ct);
        }

        public Task StopTestAsync(CancellationToken ct = default)
        {
            return RunExclusiveAsync(async () =>
            {
                await SendCommandWithHandshakeAsync("RESET", ct).ConfigureAwait(false);
                _isTestRunning = false;
            }, ct);
        }

        public async Task<TestResultSet> ReadAllResultsAsync(CancellationToken ct = default)
        {
            var steps = new List<TestResult>();
            await RunExclusiveAsync(async () =>
            {
                var stepCount = await GetStepCountAsync(ct).ConfigureAwait(false);
                for (var step = 1; step <= stepCount; step++)
                {
                    steps.Add(await ReadStepCoreAsync(step, ct).ConfigureAwait(false));
                }
            }, ct).ConfigureAwait(false);

            return new TestResultSet
            {
                Steps = steps,
                // OMNIA protokolünde AİNUO'daki gibi native bir "grup sonucu" kavramı
                // yok; bu alan kasıtlı olarak Unmeasured bırakılır.
                GroupStatus = GroupTestStatus.Unmeasured
            };
        }

        public async Task<TestResult> ReadStepAsync(int stepNumber, CancellationToken ct = default)
        {
            TestResult result = null;
            await RunExclusiveAsync(async () =>
            {
                result = await ReadStepCoreAsync(stepNumber, ct).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
            return result;
        }

        public async Task<DeviceStatus> GetStatusAsync(CancellationToken ct = default)
        {
            string identity = null;

            try
            {
                await RunExclusiveAsync(async () =>
                {
                    identity = await SendCommandWithHandshakeAndReadAsync("*IDN?", ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
            }
            catch (DeviceCommunicationException ex)
            {
                _logger.LogWarning(ex, "OMNIA *IDN? sorgusu başarısız oldu.");
            }

            return new DeviceStatus
            {
                IsConnected = _transport?.IsOpen ?? false,
                IsTestRunning = _isTestRunning,
                DeviceIdentity = identity
            };
        }

        private async Task<TestResult> ReadStepCoreAsync(int stepNumber, CancellationToken ct)
        {
            var raw = await SendCommandWithHandshakeAndReadAsync($"RD {stepNumber}?", ct).ConfigureAwait(false);
            return ParseRdResponse(raw, stepNumber);
        }

        private async Task RunExclusiveAsync(Func<Task> command, CancellationToken ct)
        {
            EnsureConnected();
            await _commandLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await command().ConfigureAwait(false);
            }
            finally
            {
                _commandLock.Release();
            }
        }

        /// <summary>
        /// ST? "Step Total quantity in file" döner (FT? ise dosya sayısıdır, karıştırılmamalı).
        /// OMNIA'da step no dosyadaki kayıtlı sıradır (yürütme sırası değil); bu fark
        /// çağıran kod için görünmez tutulur.
        /// </summary>
        private async Task<int> GetStepCountAsync(CancellationToken ct)
        {
            var raw = await SendCommandWithHandshakeAndReadAsync("ST?", ct).ConfigureAwait(false);

            if (!int.TryParse(raw?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
            {
                throw new DeviceCommunicationException("ST? yanıtından adım sayısı okunamadı.", raw);
            }

            return count;
        }

        /// <summary>
        /// Komutu gönderip ACK/NAK onayını bekler. Gönderim öncesi giriş tamponu
        /// boşaltılır: seri port bayt akışı olduğu için okuma tampondaki en eski veriyi
        /// döndürür, dolayısıyla birikmiş artık veri (zaman aşımına uğramış bir okumanın
        /// geciken yanıtı, okunmamış ACK/NAK baytı) temizlenmezse handshake ve veri
        /// okumaları kalıcı olarak komutların gerisinde kalır.
        ///
        /// Not: OMNIA yanıtları AN16'daki gibi komut echo'su içermediğinden (örn.
        /// "01,ACW,Pass,1.24,...") yanıtı komutla önekten eşleştirmek mümkün değildir;
        /// bu cihazda tek koruma tamponun temiz tutulmasıdır.
        /// </summary>
        private async Task SendCommandWithHandshakeAsync(string command, CancellationToken ct)
        {
            await _transport.DiscardInputAsync(ct).ConfigureAwait(false);
            await _transport.WriteAsync(command + "\n", ct).ConfigureAwait(false);
            await AwaitAckAsync(ct).ConfigureAwait(false);
        }

        private async Task<string> SendCommandWithHandshakeAndReadAsync(string command, CancellationToken ct)
        {
            await SendCommandWithHandshakeAsync(command, ct).ConfigureAwait(false);
            return await _transport.ReadAsync(ct).ConfigureAwait(false);
        }

        private async Task AwaitAckAsync(CancellationToken ct)
        {
            var response = await _transport.ReadByteAsync(ct).ConfigureAwait(false);

            if (response == Nak)
            {
                throw new DeviceCommunicationException("Cihaz komutu NAK ile reddetti.");
            }

            if (response != Ack)
            {
                throw new DeviceCommunicationException($"Beklenmeyen handshake yanıtı: {response}");
            }
        }

        /// <summary>
        /// Format: {step, test type, status, meter 1, meter 2, meter 3[, meter 4]} —
        /// birimsiz, sadece sayısal değer. ACW testi 4 metre gösterir; şu an sadece
        /// meter1 (ilk ölçüm) TestResult.MeasuredValue'ya yazılır, ek metreler
        /// modellenmiyor (TestResult tek ölçüm alanı taşıyor).
        /// </summary>
        private TestResult ParseRdResponse(string raw, int stepNumber)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new DeviceCommunicationException($"RD {stepNumber}? yanıtı boş geldi.", raw);
            }

            var fields = raw.Trim().Split(',');

            if (fields.Length < 4)
            {
                _logger.LogWarning("RD {Step}? yanıtı beklenen alan sayısında değil: {Raw}", stepNumber, raw);
                throw new DeviceCommunicationException($"RD {stepNumber}? yanıtı beklenen alan sayısında değil.", raw);
            }

            if (!int.TryParse(fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var step))
            {
                step = stepNumber;
            }

            var testTypeText = fields[1].Trim();
            var statusText = fields[2].Trim();

            if (!double.TryParse(fields[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var meter1))
            {
                throw new DeviceCommunicationException($"RD {stepNumber}? ölçüm değeri ayrıştırılamadı.", raw);
            }

            return new TestResult
            {
                Step = step,
                TestType = TestTypeMap.TryGetValue(testTypeText, out var testType) ? testType : TestType.Unknown,
                Status = StatusMap.TryGetValue(statusText, out var status) ? status : TestStatus.Unknown,
                MeasuredValue = meter1,
                RawResponse = raw
            };
        }

        private void EnsureConnected()
        {
            if (_transport == null || !_transport.IsOpen)
            {
                throw new DeviceCommunicationException("Cihaz bağlı değil. Önce ConnectAsync çağrılmalı.");
            }
        }

        public void Dispose()
        {
            if (_ownsTransport && _transport is IDisposable disposable)
            {
                disposable.Dispose();
            }

            _commandLock.Dispose();
        }
    }
}
