using System;
using System.Drawing;
using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Adapters;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Factory;
using Electrical_Test_Device_Communication_Dll.Models;
using Electrical_Test_Device_Communication_Dll.TestHarness.Infrastructure;
using Electrical_Test_Device_Communication_Dll.Transport;
using Microsoft.Extensions.Logging;

namespace Electrical_Test_Device_Communication_Dll.TestHarness
{
    /// <summary>
    /// Kütüphaneyi gerçek cihazla canlı denemek için kullanılan test arayüzü.
    /// Adaptörler doğrudan (fabrika yerine) bir ITransport ile kurulur; böylece
    /// transport sarmalanarak tüm ham trafik ekranda izlenebilir ve ham komut
    /// gönderme imkânı sağlanır.
    /// </summary>
    public partial class MainForm : Form
    {
        private LoggingTransport _transport;
        private IDeviceAdapter _adapter;

        public MainForm()
        {
            InitializeComponent();
            SetupGrid();
            PopulateOptions();
            WireEvents();
            RefreshPorts();
            ApplyBrandDefaults();
            ApplyTransportSelection();
        }

        /// <summary>
        /// Arayüzde seçilebilen taşıma katmanları. Kütüphane tarafında karşılığı
        /// SerialConnectionOptions / TcpConnectionOptions tipleridir.
        /// </summary>
        private enum TransportKind
        {
            Seri,
            Ethernet
        }

        private DeviceBrand SelectedBrand =>
            _brandCombo.SelectedItem is DeviceBrand brand ? brand : DeviceBrand.Ainuo;

        private TransportKind SelectedTransport =>
            _transportCombo.SelectedItem is TransportKind kind ? kind : TransportKind.Seri;

        /// <summary>AN16 gönderim terminatörü \r\n, OMNIA ise NL (0x0A) kullanır.</summary>
        private string CommandTerminator => SelectedBrand == DeviceBrand.Omnia ? "\n" : "\r\n";

        private void SetupGrid()
        {
            _resultsGrid.Columns.Add("step", "Adım");
            _resultsGrid.Columns.Add("type", "Test Tipi");
            _resultsGrid.Columns.Add("status", "Durum");
            _resultsGrid.Columns.Add("measured", "Ölçüm");
            _resultsGrid.Columns.Add("unit", "Birim");
            _resultsGrid.Columns.Add("output", "Çıkış");
            _resultsGrid.Columns.Add("elapsed", "Süre (s)");
            _resultsGrid.Columns.Add("raw", "Ham Yanıt");

            _resultsGrid.Columns["step"].FillWeight = 45;
            _resultsGrid.Columns["type"].FillWeight = 80;
            _resultsGrid.Columns["status"].FillWeight = 110;
            _resultsGrid.Columns["measured"].FillWeight = 70;
            _resultsGrid.Columns["unit"].FillWeight = 50;
            _resultsGrid.Columns["output"].FillWeight = 60;
            _resultsGrid.Columns["elapsed"].FillWeight = 60;
            _resultsGrid.Columns["raw"].FillWeight = 200;
        }

        private void PopulateOptions()
        {
            _brandCombo.Items.Add(DeviceBrand.Ainuo);
            _brandCombo.Items.Add(DeviceBrand.Omnia);
            _brandCombo.SelectedIndex = 0;

            _transportCombo.Items.Add(TransportKind.Seri);
            _transportCombo.Items.Add(TransportKind.Ethernet);
            _transportCombo.SelectedIndex = 0;

            _baudCombo.Items.AddRange(new object[] { 9600, 19200, 38400, 57600, 115200 });

            _parityCombo.Items.AddRange(new object[] { Parity.None, Parity.Odd, Parity.Even, Parity.Mark, Parity.Space });
            _parityCombo.SelectedItem = Parity.None;

            _stopBitsCombo.Items.AddRange(new object[] { StopBits.One, StopBits.OnePointFive, StopBits.Two });
            _stopBitsCombo.SelectedItem = StopBits.One;
        }

        private void WireEvents()
        {
            _refreshPortsButton.Click += (s, e) => RefreshPorts();
            _brandCombo.SelectedIndexChanged += (s, e) => ApplyBrandDefaults();
            _transportCombo.SelectedIndexChanged += (s, e) => ApplyTransportSelection();

            _connectButton.Click += async (s, e) => await ConnectAsync();
            _disconnectButton.Click += async (s, e) => await DisconnectAsync();

            _startTestButton.Click += async (s, e) => await StartTestAsync();
            _stopTestButton.Click += async (s, e) => await RunAsync("Testi durdur (RESET)",
                ct => _adapter.StopTestAsync(ct));

            _readAllButton.Click += async (s, e) => await ReadAllResultsAsync();
            _readStepButton.Click += async (s, e) => await ReadStepAsync();
            _statusQueryButton.Click += async (s, e) => await QueryStatusAsync();

            _sendRawButton.Click += async (s, e) => await SendRawCommandAsync();
            _rawCommandText.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await SendRawCommandAsync();
                }
            };

            _discardInputButton.Click += async (s, e) => await RunAsync("Giriş tamponunu boşalt",
                ct => _transport.DiscardInputAsync(ct));

            _clearLogButton.Click += (s, e) => _logBox.Clear();
            FormClosing += (s, e) => Cleanup();
        }

        private void RefreshPorts()
        {
            var current = _portCombo.Text;
            _portCombo.Items.Clear();

            var ports = SerialPort.GetPortNames();
            Array.Sort(ports, StringComparer.OrdinalIgnoreCase);
            _portCombo.Items.AddRange(ports);

            if (!string.IsNullOrEmpty(current) && Array.IndexOf(ports, current) >= 0)
            {
                _portCombo.Text = current;
            }
            else if (ports.Length > 0)
            {
                _portCombo.SelectedIndex = 0;
            }

            AppendLog(LogKind.Info, ports.Length > 0
                ? $"Bulunan portlar: {string.Join(", ", ports)}"
                : "Sistemde seri port bulunamadı.");
        }

        /// <summary>
        /// Manuellerdeki varsayılanları uygular: AN16 baudrate varsayılanı 38400
        /// (9600/19200/38400 seçenekli), OMNIA ise sabit 9600 baud kullanır.
        /// Adım numarası aralıkları da cihaza göre farklıdır.
        /// </summary>
        private void ApplyBrandDefaults()
        {
            if (SelectedBrand == DeviceBrand.Omnia)
            {
                _baudCombo.Text = "9600";
                _stepNumeric.Minimum = 1;
                _stepNumeric.Maximum = 10000;
                _rawCommandText.PlaceholderText = "örn. TD?  /  RD 1?  /  ST?  /  *IDN?";
            }
            else
            {
                _baudCombo.Text = "38400";
                // Adaptör 1 tabanlı numara alır, cihaza 0 tabanlı (RD 0-49?) gönderir.
                _stepNumeric.Minimum = 1;
                _stepNumeric.Maximum = 50;
                _rawCommandText.PlaceholderText = "örn. TD?  /  RD 1?  /  ENTER-TEST";
            }
        }

        /// <summary>
        /// Seçilen taşıma katmanına göre ilgili ayar satırını etkinleştirir ve cihazın
        /// Ethernet desteğiyle ilgili kılavuz bilgisini kullanıcıya hatırlatır.
        /// </summary>
        private void ApplyTransportSelection()
        {
            var ethernet = SelectedTransport == TransportKind.Ethernet;

            _serialPanel.Enabled = !ethernet;
            _ethernetPanel.Enabled = ethernet;

            if (ethernet && SelectedBrand == DeviceBrand.Ainuo)
            {
                AppendLog(LogKind.Error,
                    "AN16 + Ethernet SAHADA DENENDİ, ÇALIŞMIYOR: cihazın 'TCP' menüsü sadece " +
                    "'TCP Server IP/Port' alanları içeriyor (kendi kimliği değil, bağlanılacak bir " +
                    "sunucunun adresi) — cihaz muhtemelen dışa doğru bir MES sunucusuna bağlanan " +
                    "TCP client, gelen bağlantı kabul eden bir server açmıyor. Ağ üzerinde ping " +
                    "dahi alınamadı. AN16 ile haberleşme için tek yol RS232'dir.");
            }
        }

        private DeviceConnectionOptions BuildOptions()
        {
            var timeout = TimeSpan.FromSeconds((double)_timeoutNumeric.Value);
            var handshake = SelectedBrand == DeviceBrand.Omnia ? HandshakeMode.AckNak : HandshakeMode.None;

            if (SelectedTransport == TransportKind.Ethernet)
            {
                if (string.IsNullOrWhiteSpace(_hostText.Text))
                {
                    throw new InvalidOperationException("Cihazın IP adresi veya host adı girilmeli.");
                }

                return new TcpConnectionOptions
                {
                    Host = _hostText.Text.Trim(),
                    Port = (int)_tcpPortNumeric.Value,
                    Timeout = timeout,
                    ConnectTimeout = timeout,
                    Handshake = handshake
                };
            }

            if (string.IsNullOrWhiteSpace(_portCombo.Text))
            {
                throw new InvalidOperationException("Bir seri port seçilmeli.");
            }

            if (!int.TryParse(_baudCombo.Text, out var baudRate) || baudRate <= 0)
            {
                throw new InvalidOperationException("Geçerli bir baud hızı girilmeli.");
            }

            return new SerialConnectionOptions
            {
                PortName = _portCombo.Text.Trim(),
                BaudRate = baudRate,
                DataBits = (int)_dataBitsNumeric.Value,
                Parity = (Parity)_parityCombo.SelectedItem,
                StopBits = (StopBits)_stopBitsCombo.SelectedItem,
                Timeout = timeout,
                Handshake = handshake
            };
        }

        private static string DescribeTarget(DeviceConnectionOptions options)
        {
            switch (options)
            {
                case TcpConnectionOptions tcp:
                    return $"{tcp.Host}:{tcp.Port}";
                case SerialConnectionOptions serial:
                    return $"{serial.PortName} {serial.BaudRate}/{serial.DataBits}/{serial.Parity}/{serial.StopBits}";
                default:
                    return options.GetType().Name;
            }
        }

        private async Task ConnectAsync()
        {
            try
            {
                var options = BuildOptions();
                var brand = SelectedBrand;

                AppendLog(LogKind.Operation,
                    $"▶ Bağlanılıyor: {brand} @ {DescribeTarget(options)}, " +
                    $"zaman aşımı {options.Timeout.TotalSeconds:0}s");

                // Transport'u fabrika üzerinden kurup log sarmalayıcısına alıyoruz: adaptör
                // hazır bir ITransport aldığında kendisi transport kurmaz, böylece ham trafik
                // izlenebilir ve ham komut gönderilebilir.
                _transport = new LoggingTransport(TransportFactory.Create(options), OnTraffic);
                _adapter = CreateAdapter(brand, _transport);

                await _adapter.ConnectAsync(options);

                SetConnectedState(true, $"● Bağlı — {brand} @ {DescribeTarget(options)}");
                AppendLog(LogKind.Success, "✓ Bağlantı kuruldu.");
            }
            catch (Exception ex)
            {
                LogException("Bağlantı kurulamadı", ex);
                Cleanup();
                SetConnectedState(false, "● Bağlı değil");
            }
        }

        /// <summary>
        /// Fabrika yerine adaptörler doğrudan kurulur; test aracının ham trafiği
        /// görebilmesi için transport'u kendisinin sağlaması gerekir.
        /// </summary>
        private IDeviceAdapter CreateAdapter(DeviceBrand brand, ITransport transport)
        {
            switch (brand)
            {
                case DeviceBrand.Ainuo:
                    return new AinuoAdapter(transport, new DelegateLogger<AinuoAdapter>(OnAdapterLog));
                case DeviceBrand.Omnia:
                    return new OmniaAdapter(transport, new DelegateLogger<OmniaAdapter>(OnAdapterLog));
                default:
                    throw new NotSupportedException($"Desteklenmeyen cihaz: {brand}");
            }
        }

        private async Task DisconnectAsync()
        {
            try
            {
                if (_adapter != null)
                {
                    await _adapter.DisconnectAsync();
                }
            }
            catch (Exception ex)
            {
                LogException("Bağlantı kapatılırken hata", ex);
            }
            finally
            {
                Cleanup();
                SetConnectedState(false, "● Bağlı değil");
            }
        }

        private async Task StartTestAsync()
        {
            if (_confirmBeforeTestCheck.Checked)
            {
                var answer = MessageBox.Show(
                    "TEST komutu cihazın yüksek gerilim çıkışını etkinleştirir.\n\n" +
                    "Test alanının güvenli olduğundan ve DUT bağlantılarının doğru " +
                    "yapıldığından emin misiniz?",
                    "Test başlatma onayı",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);

                if (answer != DialogResult.Yes)
                {
                    AppendLog(LogKind.Info, "Test başlatma kullanıcı tarafından iptal edildi.");
                    return;
                }
            }

            await RunAsync("Testi başlat (TEST)", ct => _adapter.StartTestAsync(ct));
        }

        private async Task ReadAllResultsAsync()
        {
            await RunAsync("Tüm sonuçları oku", async ct =>
            {
                var results = await _adapter.ReadAllResultsAsync(ct);
                ShowResults(results);
                AppendLog(LogKind.Info,
                    $"{results.Steps.Count} adım okundu. Grup sonucu: {results.GroupStatus}");
            });
        }

        private async Task ReadStepAsync()
        {
            var step = (int)_stepNumeric.Value;
            await RunAsync($"Adım oku (RD {step}?)", async ct =>
            {
                var result = await _adapter.ReadStepAsync(step, ct);
                _resultsGrid.Rows.Clear();
                AddResultRow(result);
                _groupStatusLabel.Text = "Grup sonucu: — (tek adım okuması)";
            });
        }

        private async Task QueryStatusAsync()
        {
            await RunAsync("Cihaz durumunu sorgula", async ct =>
            {
                var status = await _adapter.GetStatusAsync(ct);
                AppendLog(LogKind.Info,
                    $"Bağlı: {status.IsConnected} | Test sürüyor: {status.IsTestRunning} | " +
                    $"Kimlik: {status.DeviceIdentity ?? "—"}");
            });
        }

        /// <summary>
        /// Ham komut gönderir. OMNIA her komuttan sonra ACK/NAK döndürdüğü için
        /// handshake baytı otomatik okunur; AN16'da handshake yoktur.
        /// </summary>
        private async Task SendRawCommandAsync()
        {
            var command = _rawCommandText.Text.Trim();
            if (string.IsNullOrEmpty(command))
            {
                return;
            }

            await RunAsync($"Ham komut: {command}", async ct =>
            {
                await _transport.WriteAsync(command + CommandTerminator, ct);

                if (SelectedBrand == DeviceBrand.Omnia)
                {
                    var handshake = await _transport.ReadByteAsync(ct);
                    if (handshake == 0x15)
                    {
                        throw new DeviceCommunicationException("Cihaz komutu NAK ile reddetti.");
                    }
                }

                if (_expectResponseCheck.Checked)
                {
                    await _transport.ReadAsync(ct);
                }
            });
        }

        /// <summary>
        /// Komutları sırayla çalıştırır; komut çalışırken panel kilitlenir, hatalar
        /// ham yanıtla birlikte kayda yazılır.
        /// </summary>
        private async Task RunAsync(string title, Func<CancellationToken, Task> body)
        {
            if (_adapter == null || _transport == null)
            {
                AppendLog(LogKind.Error, "Cihaz bağlı değil.");
                return;
            }

            _commandGroup.Enabled = false;
            AppendLog(LogKind.Operation, $"▶ {title}");

            try
            {
                await body(CancellationToken.None);
                AppendLog(LogKind.Success, $"✓ {title} — tamamlandı");
            }
            catch (Exception ex)
            {
                LogException(title, ex);
            }
            finally
            {
                _commandGroup.Enabled = _adapter != null;
            }
        }

        private void ShowResults(TestResultSet results)
        {
            _resultsGrid.Rows.Clear();

            foreach (var step in results.Steps)
            {
                AddResultRow(step);
            }

            _groupStatusLabel.Text = $"Grup sonucu: {results.GroupStatus}";
            _groupStatusLabel.ForeColor = results.GroupStatus == GroupTestStatus.Pass
                ? Color.ForestGreen
                : results.GroupStatus == GroupTestStatus.Fail
                    ? Color.Firebrick
                    : SystemColors.ControlText;
        }

        private void AddResultRow(TestResult result)
        {
            var index = _resultsGrid.Rows.Add(
                result.Step,
                result.TestType,
                result.Status,
                result.MeasuredValue,
                result.Unit,
                result.OutputValue.HasValue ? result.OutputValue.Value.ToString() : "—",
                result.ElapsedTime.HasValue ? result.ElapsedTime.Value.TotalSeconds.ToString("0.0") : "—",
                result.RawResponse);

            var row = _resultsGrid.Rows[index];
            switch (result.Status)
            {
                case TestStatus.Pass:
                    row.DefaultCellStyle.BackColor = Color.FromArgb(226, 245, 226);
                    break;
                case TestStatus.Running:
                case TestStatus.Dwelling:
                case TestStatus.Delaying:
                case TestStatus.RampingUp:
                case TestStatus.RampingDown:
                case TestStatus.NotTested:
                    row.DefaultCellStyle.BackColor = Color.FromArgb(240, 240, 240);
                    break;
                case TestStatus.Unknown:
                    row.DefaultCellStyle.BackColor = Color.FromArgb(255, 246, 214);
                    break;
                default:
                    row.DefaultCellStyle.BackColor = Color.FromArgb(252, 227, 227);
                    break;
            }
        }

        private void SetConnectedState(bool connected, string statusText)
        {
            _connectButton.Enabled = !connected;
            _disconnectButton.Enabled = connected;
            _commandGroup.Enabled = connected;

            _brandCombo.Enabled = !connected;
            _transportCombo.Enabled = !connected;
            _timeoutNumeric.Enabled = !connected;

            _serialPanel.Enabled = !connected && SelectedTransport == TransportKind.Seri;
            _ethernetPanel.Enabled = !connected && SelectedTransport == TransportKind.Ethernet;

            _statusLabel.Text = statusText;
            _statusLabel.ForeColor = connected ? Color.ForestGreen : Color.Firebrick;
        }

        private void Cleanup()
        {
            _adapter?.Dispose();
            _adapter = null;

            _transport?.Dispose();
            _transport = null;
        }

        private void OnTraffic(TrafficDirection direction, string message)
        {
            switch (direction)
            {
                case TrafficDirection.Sent:
                    AppendLog(LogKind.Sent, "→ " + message);
                    break;
                case TrafficDirection.Received:
                    AppendLog(LogKind.Received, "← " + message);
                    break;
                default:
                    AppendLog(LogKind.Info, message);
                    break;
            }
        }

        private void OnAdapterLog(LogLevel level, string message, Exception exception)
        {
            var kind = level >= LogLevel.Warning ? LogKind.Error : LogKind.Info;
            AppendLog(kind, $"[{level}] {message}");
        }

        private void LogException(string context, Exception ex)
        {
            if (ex is DeviceCommunicationException deviceException)
            {
                AppendLog(LogKind.Error, $"✗ {context} — {deviceException.Message}");

                if (!string.IsNullOrEmpty(deviceException.RawResponse))
                {
                    AppendLog(LogKind.Error,
                        $"   Ham yanıt: {deviceException.RawResponse.Replace("\r", "\\r").Replace("\n", "\\n")}");
                }

                if (deviceException.InnerException != null)
                {
                    AppendLog(LogKind.Error, $"   İç hata: {deviceException.InnerException.Message}");
                }
            }
            else
            {
                AppendLog(LogKind.Error, $"✗ {context} — {ex.GetType().Name}: {ex.Message}");
            }
        }

        private enum LogKind
        {
            Info,
            Sent,
            Received,
            Operation,
            Success,
            Error
        }

        private void AppendLog(LogKind kind, string message)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => AppendLog(kind, message)));
                return;
            }

            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.SelectionLength = 0;
            _logBox.SelectionColor = ColorFor(kind);
            _logBox.AppendText($"{DateTime.Now:HH:mm:ss.fff}  {message}{Environment.NewLine}");
            _logBox.SelectionColor = _logBox.ForeColor;

            if (_autoScrollCheck.Checked)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
        }

        private static Color ColorFor(LogKind kind)
        {
            switch (kind)
            {
                case LogKind.Sent:
                    return Color.FromArgb(120, 190, 255);
                case LogKind.Received:
                    return Color.FromArgb(150, 230, 150);
                case LogKind.Operation:
                    return Color.White;
                case LogKind.Success:
                    return Color.FromArgb(120, 220, 170);
                case LogKind.Error:
                    return Color.FromArgb(255, 140, 130);
                default:
                    return Color.Gainsboro;
            }
        }
    }
}
