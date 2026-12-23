using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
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
    /// AİNUO AN16 serisi cihazlar için IDeviceAdapter implementasyonu.
    /// Kaynak: "AN16 Series Intelligent Safety Analyzer" kullanıcı kılavuzu, Appendix B
    /// (Protocol) ve Appendix C (Communication operation process).
    ///
    /// Protokol: ASCII, komut satırı büyük/küçük harfe duyarsız. Cihaza gönderirken
    /// terminatör \r\n veya \r; cihazdan gelen yanıtların terminatörü \n'dir. Handshake
    /// yok — kontrol komutları (TEST/RESET) cihaz tarafından aynen echo edilir.
    ///
    /// Adım numaraları: cihaz adımları 0'dan numaralar (RD nn?, nn = 0-49 → 1-50. adımlar).
    /// Bu adaptör dışarıya 1'den başlayan numara verir ve alır; OMNIA ile aynı düzen.
    ///
    /// Bilinçli olarak desteklenmeyen kısımlar (RawResponse'ta ham veri kaybolmaz):
    /// - Paralel test yanıtı (aynı anda iki istasyon + touch current/power'a özgü ek
    ///   alanlar, örn. "MD-A,U1/2/3" veya güç faktörü) parse edilmez.
    /// </summary>
    public class AinuoAdapter : IDeviceAdapter
    {
        /// <summary>
        /// Bir yanıt beklenirken en fazla kaç ilgisiz/artık satırın atlanacağı. Sonsuz
        /// döngüyü önler; bu sayı aşılırsa haberleşme hatası fırlatılır.
        /// </summary>
        private const int MaxStaleLinesSkipped = 5;

        private static readonly Regex NumericPrefixPattern = new Regex(@"^[><]?\s*(-?\d+(\.\d+)?)\s*(.*)$", RegexOptions.Compiled);
        private static readonly Regex EchoPrefixPattern = new Regex(@"^(TD\?|RD)\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Item kodu -> TestType. Appendix B, "Item code" tablosu.
        private static readonly Dictionary<int, TestType> ItemCodeMap = new Dictionary<int, TestType>
        {
            [0] = TestType.Acw,
            [1] = TestType.Dcw,
            [2] = TestType.Ir,
            [3] = TestType.Ground,
            [4] = TestType.TouchCurrent,
            [5] = TestType.LnCircuit,
            [6] = TestType.Power,
            [7] = TestType.LowVoltageStart,
            [8] = TestType.Waiting
        };

        // Tek-adım sonuç kodu -> TestStatus. Appendix B, "Test conclusion code for each item".
        private static readonly Dictionary<int, TestStatus> ConclusionCodeMap = new Dictionary<int, TestStatus>
        {
            [0xFF] = TestStatus.NotTested,
            // Kılavuzda yok; sahada test edilmemiş adımlar için 0xFF yerine -1 geldi.
            [-1] = TestStatus.NotTested,
            [0] = TestStatus.Running,
            [1] = TestStatus.Pass,
            [2] = TestStatus.FailUpper,
            [3] = TestStatus.FailLower,
            [4] = TestStatus.ArcFailure,
            [5] = TestStatus.LeakageProtection,
            [6] = TestStatus.HardwareProtection,
            [7] = TestStatus.OpenCircuitProtection,
            [8] = TestStatus.LcGroundLiveTest,
            [9] = TestStatus.LcGroundNeutralTest,
            [10] = TestStatus.LcLoadVoltageExceedsUpper,
            [11] = TestStatus.LcLoadVoltageExceedsLower,
            [12] = TestStatus.LcMdProtection,
            [13] = TestStatus.LcCurrentOverload,
            [14] = TestStatus.LcOtherState,
            [15] = TestStatus.PaVoltageExceedsUpper,
            [16] = TestStatus.PaVoltageExceedsLower,
            [17] = TestStatus.PaCurrentExceedsUpper,
            [18] = TestStatus.PaCurrentExceedsLower,
            [19] = TestStatus.PaPowerFactorExceedsUpper,
            [20] = TestStatus.PaPowerFactorExceedsLower,
            [21] = TestStatus.LcPhaseLiveTest,
            [22] = TestStatus.LcPhaseNeutralTest,
            [30] = TestStatus.Aborted,
            [41] = TestStatus.OvercurrentShortCircuit,
            [42] = TestStatus.OvershootAlarm,
            [43] = TestStatus.OverloadBreakdown,
            [45] = TestStatus.Breakdown,
            [48] = TestStatus.GroundOverload
        };

        // Grup sonucu kodu -> GroupTestStatus. Appendix B, "Group conclusion result code".
        private static readonly Dictionary<int, GroupTestStatus> GroupCodeMap = new Dictionary<int, GroupTestStatus>
        {
            [-1] = GroupTestStatus.Unmeasured,
            [0] = GroupTestStatus.Running,
            [1] = GroupTestStatus.Pass,
            [2] = GroupTestStatus.Fail,
            [30] = GroupTestStatus.Aborted
        };

        private readonly ILogger<AinuoAdapter> _logger;
        private readonly bool _ownsTransport;

        // Seri port tek bir bayt akışıdır: periyodik sorgu ile operatör komutu aynı anda
        // gönderilirse yanıtlar karışır. Her komut bu kilit altında sırayla çalışır.
        private readonly SemaphoreSlim _commandLock = new SemaphoreSlim(1, 1);
        private ITransport _transport;
        private bool _isTestRunning;

        public AinuoAdapter(ITransport transport = null, ILogger<AinuoAdapter> logger = null)
        {
            _transport = transport;
            _ownsTransport = transport == null;
            _logger = logger ?? NullLogger<AinuoAdapter>.Instance;
        }

        public async Task ConnectAsync(DeviceConnectionOptions options, CancellationToken ct = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            // AN16 + Ethernet sahada denendi, çalışmadı: cihazın TCP menüsü onu TCP client
            // yapıyor, gelen bağlantı kabul etmiyor (bkz. TcpConnectionOptions). Tek yol RS232.
            if (!(options is SerialConnectionOptions))
            {
                throw new NotSupportedException(
                    $"AİNUO AN16 yalnızca RS232 (SerialConnectionOptions) ile desteklenir; verilen: {options.GetType().Name}.");
            }

            if (_transport == null)
            {
                _transport = TransportFactory.Create(options);
            }

            await _transport.OpenAsync(ct).ConfigureAwait(false);
            _logger.LogDebug("AİNUO cihazına bağlanıldı ({Transport}).", options.GetType().Name);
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
                await SendControlCommandAsync("TEST", ct).ConfigureAwait(false);
                _isTestRunning = true;
            }, ct);
        }

        public Task StopTestAsync(CancellationToken ct = default)
        {
            return RunExclusiveAsync(async () =>
            {
                await SendControlCommandAsync("RESET", ct).ConfigureAwait(false);
                _isTestRunning = false;
            }, ct);
        }

        public async Task<TestResultSet> ReadAllResultsAsync(CancellationToken ct = default)
        {
            TestResultSet result = null;
            await RunExclusiveAsync(async () =>
            {
                var raw = await SendCommandAndReadAsync("TD?", "TD?", ct).ConfigureAwait(false);
                result = ParseTdResponse(raw);
            }, ct).ConfigureAwait(false);
            return result;
        }

        /// <param name="stepNumber">1'den başlayan adım numarası (cihaza 0 tabanlı gönderilir).</param>
        public async Task<TestResult> ReadStepAsync(int stepNumber, CancellationToken ct = default)
        {
            if (stepNumber < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(stepNumber), stepNumber, "Adım numarası 1'den başlar.");
            }

            TestResult result = null;
            await RunExclusiveAsync(async () =>
            {
                var raw = await SendCommandAndReadAsync($"RD {stepNumber - 1}?", "RD", ct).ConfigureAwait(false);
                result = ParseRdResponse(raw, stepNumber);
            }, ct).ConfigureAwait(false);
            return result;
        }

        public Task<DeviceStatus> GetStatusAsync(CancellationToken ct = default)
        {
            return Task.FromResult(new DeviceStatus
            {
                IsConnected = _transport?.IsOpen ?? false,
                IsTestRunning = _isTestRunning
            });
        }

        /// <summary>
        /// Kontrol komutları (TEST/RESET) cihaz tarafından aynen echo edilir; echo
        /// beklenenle uyuşmuyorsa haberleşme hatası olarak ele alınır.
        /// </summary>
        private async Task SendControlCommandAsync(string command, CancellationToken ct)
        {
            await SendAndReadMatchingAsync(command, command, ct).ConfigureAwait(false);
        }

        private Task<string> SendCommandAndReadAsync(string command, string expectedPrefix, CancellationToken ct)
        {
            return SendAndReadMatchingAsync(command, expectedPrefix, ct);
        }

        /// <summary>
        /// Komutu gönderip yanıtını okur. Seri port bir bayt akışı olduğundan "yazdıktan
        /// sonra okunan ilk satır" ile "gönderilen komutun yanıtı" aynı şey değildir;
        /// bu yüzden iki koruma uygulanır:
        ///
        /// 1. Gönderim öncesi giriş tamponu boşaltılır. Aksi halde birikmiş eski satırlar
        ///    (önceki testin otomatik upload mesajı — bkz. kılavuz 4.3.12, zaman aşımına
        ///    uğramış bir okumanın geciken yanıtı, tüketilmemiş echo) yüzünden her sorgu
        ///    bir öncekinin yanıtını okur ve kayma kalıcı hale gelir.
        /// 2. AN16 yanıtları kendini tanıtır (TD? sorgusunun yanıtı "TD?" ile, RD n?
        ///    sorgusunun yanıtı "RD" ile başlar). Beklenen öneke uymayan satırlar artık
        ///    veri kabul edilip atlanır.
        ///
        /// Sınır: otomatik upload mesajı TD? yanıtıyla aynı biçimde olduğundan, tampon
        /// boşaltıldıktan SONRA gelen bir upload mesajı önekten ayırt edilemez. Katı
        /// istek/yanıt kullanımında cihazın otomatik upload ayarı kapatılmalıdır.
        /// </summary>
        private async Task<string> SendAndReadMatchingAsync(string command, string expectedPrefix, CancellationToken ct)
        {
            await _transport.DiscardInputAsync(ct).ConfigureAwait(false);
            await _transport.WriteAsync(command + "\r\n", ct).ConfigureAwait(false);

            for (var attempt = 0; attempt <= MaxStaleLinesSkipped; attempt++)
            {
                var line = await _transport.ReadAsync(ct).ConfigureAwait(false);

                if (line != null &&
                    line.TrimStart().StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return line;
                }

                _logger.LogWarning(
                    "'{Command}' komutunun yanıtı beklenirken '{Prefix}' ile başlamayan satır atlandı: {Line}",
                    command, expectedPrefix, line);
            }

            throw new DeviceCommunicationException(
                $"'{command}' komutunun yanıtı alınamadı: {MaxStaleLinesSkipped + 1} satır okundu, " +
                $"hiçbiri '{expectedPrefix}' ile başlamıyor.");
        }

        private void EnsureConnected()
        {
            if (_transport == null || !_transport.IsOpen)
            {
                throw new DeviceCommunicationException("Cihaz bağlı değil. Önce ConnectAsync çağrılmalı.");
            }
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
        /// TD? yanıtı: "TD? step;step;...;grup_sonucu". Her step token'ı kendi içinde
        /// "itemcode,value,conclusion_code" olarak virgülle ayrılmıştır. Son ';'den
        /// sonraki tek eleman adım değil, grup sonucudur.
        /// </summary>
        private TestResultSet ParseTdResponse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new DeviceCommunicationException("TD? yanıtı boş geldi.", raw);
            }

            var body = EchoPrefixPattern.Replace(raw.Trim(), string.Empty).Trim();
            var parts = body.Split(';');

            if (parts.Length < 2)
            {
                throw new DeviceCommunicationException("TD? yanıtı beklenen formatta değil (grup sonucu bulunamadı).", raw);
            }

            var steps = new List<TestResult>();
            for (var i = 0; i < parts.Length - 1; i++)
            {
                steps.Add(ParseStepFields(parts[i], i + 1, raw));
            }

            var groupToken = parts[parts.Length - 1].Trim();
            if (!int.TryParse(groupToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out var groupCode))
            {
                throw new DeviceCommunicationException("TD? yanıtındaki grup sonucu ayrıştırılamadı.", raw);
            }

            return new TestResultSet
            {
                Steps = steps,
                GroupStatus = GroupCodeMap.TryGetValue(groupCode, out var groupStatus) ? groupStatus : GroupTestStatus.Unmeasured
            };
        }

        /// <summary>
        /// TD? içindeki bir step token'ı: "itemcode,value,conclusion_code".
        /// </summary>
        private TestResult ParseStepFields(string token, int step, string rawResponse)
        {
            var fields = token.Split(',');
            if (fields.Length < 3)
            {
                _logger.LogWarning("Adım {Step} için AİNUO TD? token'ı ayrıştırılamadı: {Token}", step, token);
                throw new DeviceCommunicationException($"Adım {step} için TD? verisi beklenen alan sayısında değil.", rawResponse);
            }

            if (!int.TryParse(fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemCode))
            {
                throw new DeviceCommunicationException($"Adım {step} için item kodu ayrıştırılamadı.", rawResponse);
            }

            if (!int.TryParse(fields[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var conclusionCode))
            {
                throw new DeviceCommunicationException($"Adım {step} için sonuç kodu ayrıştırılamadı.", rawResponse);
            }

            var (value, unit) = ParseNumericWithUnit(fields[1]);

            return new TestResult
            {
                Step = step,
                TestType = ItemCodeMap.TryGetValue(itemCode, out var testType) ? testType : TestType.Unknown,
                Status = ConclusionCodeMap.TryGetValue(conclusionCode, out var status) ? status : TestStatus.UnrecognizedCode,
                MeasuredValue = value,
                Unit = unit,
                RawResponse = rawResponse
            };
        }

        /// <summary>
        /// RD nn? yanıtı: "RD step,itemcode,conclusion_code,time,output,measurement"
        /// (tekli/unparallel test). Paralel test formatı desteklenmiyor.
        /// </summary>
        private TestResult ParseRdResponse(string raw, int requestedStep)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new DeviceCommunicationException($"RD {requestedStep}? yanıtı boş geldi.", raw);
            }

            var body = EchoPrefixPattern.Replace(raw.Trim(), string.Empty).Trim();
            var fields = body.Split(',');

            if (fields.Length < 6)
            {
                _logger.LogWarning("RD {Step}? yanıtı beklenen alan sayısında değil: {Raw}", requestedStep, raw);
                throw new DeviceCommunicationException($"RD {requestedStep}? yanıtı beklenen alan sayısında değil (paralel test yanıtı desteklenmiyor).", raw);
            }

            if (!int.TryParse(fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var deviceStep))
            {
                throw new DeviceCommunicationException($"RD {requestedStep}? adım numarası ayrıştırılamadı.", raw);
            }

            // Cihaz 0 tabanlı döner ("RD 1,..." = 2. adım).
            var step = deviceStep + 1;

            if (!int.TryParse(fields[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemCode))
            {
                throw new DeviceCommunicationException($"RD {requestedStep}? item kodu ayrıştırılamadı.", raw);
            }

            if (!int.TryParse(fields[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var conclusionCode))
            {
                throw new DeviceCommunicationException($"RD {requestedStep}? sonuç kodu ayrıştırılamadı.", raw);
            }

            var (timeValue, _) = ParseNumericWithUnit(fields[3]);
            TimeSpan? elapsed = TimeSpan.FromSeconds(timeValue);

            var (outputValue, outputUnit) = ParseNumericWithUnit(fields[4]);
            var (measuredValue, unit) = ParseNumericWithUnit(fields[5]);

            return new TestResult
            {
                Step = step,
                TestType = ItemCodeMap.TryGetValue(itemCode, out var testType) ? testType : TestType.Unknown,
                Status = ConclusionCodeMap.TryGetValue(conclusionCode, out var status) ? status : TestStatus.UnrecognizedCode,
                MeasuredValue = measuredValue,
                Unit = unit,
                OutputValue = outputValue,
                OutputUnit = outputUnit,
                ElapsedTime = elapsed,
                RawResponse = raw
            };
        }

        /// <summary>
        /// "&gt;6.40V" veya "26.10MΩ" gibi bir alandan sayısal değeri ve birim metnini
        /// ayırır. Baştaki '&gt;'/'&lt;' eşik göstergesi sayısal parse için atlanır; tam
        /// ham metin zaten RawResponse'ta korunur.
        /// </summary>
        private static (double Value, string Unit) ParseNumericWithUnit(string field)
        {
            var match = NumericPrefixPattern.Match(field.Trim());
            if (!match.Success)
            {
                return (0, field.Trim());
            }

            var value = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var unit = match.Groups[3].Value.Trim();
            return (value, unit);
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
