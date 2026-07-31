using System.Drawing;
using System.Windows.Forms;

namespace Electrical_Test_Device_Communication_Dll.TestHarness
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        private TableLayoutPanel _root;

        private GroupBox _connectionGroup;
        private ComboBox _brandCombo;
        private ComboBox _transportCombo;
        private Panel _serialPanel;
        private Panel _ethernetPanel;
        private TextBox _hostText;
        private NumericUpDown _tcpPortNumeric;
        private ComboBox _portCombo;
        private Button _refreshPortsButton;
        private ComboBox _baudCombo;
        private NumericUpDown _dataBitsNumeric;
        private ComboBox _parityCombo;
        private ComboBox _stopBitsCombo;
        private NumericUpDown _timeoutNumeric;
        private Button _connectButton;
        private Button _disconnectButton;
        private Label _statusLabel;

        private GroupBox _commandGroup;
        private Panel _commandPanel;
        private Button _startTestButton;
        private Button _stopTestButton;
        private Button _readAllButton;
        private NumericUpDown _stepNumeric;
        private Button _readStepButton;
        private Button _statusQueryButton;
        private TextBox _rawCommandText;
        private CheckBox _expectResponseCheck;
        private Button _sendRawButton;
        private Button _discardInputButton;
        private CheckBox _confirmBeforeTestCheck;

        private GroupBox _resultsGroup;
        private DataGridView _resultsGrid;
        private Label _groupStatusLabel;

        private GroupBox _logGroup;
        private RichTextBox _logBox;
        private Panel _logToolbar;
        private Button _clearLogButton;
        private CheckBox _autoScrollCheck;

        protected override void Dispose(bool disposing)
        {
            if (disposing && components != null)
            {
                components.Dispose();
            }

            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            // ---------------- Bağlantı grubu ----------------
            _connectionGroup = new GroupBox
            {
                Text = "Bağlantı",
                Dock = DockStyle.Fill,
                Padding = new Padding(6)
            };

            var brandLabel = new Label { Text = "Marka", Location = new Point(12, 29), AutoSize = true };
            _brandCombo = new ComboBox
            {
                Location = new Point(62, 25),
                Width = 95,
                DropDownStyle = ComboBoxStyle.DropDownList
            };

            var transportLabel = new Label { Text = "Bağlantı", Location = new Point(172, 29), AutoSize = true };
            _transportCombo = new ComboBox
            {
                Location = new Point(232, 25),
                Width = 130,
                DropDownStyle = ComboBoxStyle.DropDownList
            };

            var timeoutLabel = new Label { Text = "Zaman aşımı (sn)", Location = new Point(382, 29), AutoSize = true };
            _timeoutNumeric = new NumericUpDown
            {
                Location = new Point(486, 25),
                Width = 60,
                Minimum = 1,
                Maximum = 120,
                Value = 5
            };

            // --- Seri port satırı ---
            _serialPanel = new Panel { Location = new Point(6, 54), Size = new Size(1060, 32) };

            var portLabel = new Label { Text = "Port", Location = new Point(6, 8), AutoSize = true };
            _portCombo = new ComboBox
            {
                Location = new Point(44, 4),
                Width = 95,
                DropDownStyle = ComboBoxStyle.DropDown
            };
            _refreshPortsButton = new Button
            {
                Text = "⟳",
                Location = new Point(143, 3),
                Size = new Size(30, 25)
            };

            var baudLabel = new Label { Text = "Baud", Location = new Point(184, 8), AutoSize = true };
            _baudCombo = new ComboBox
            {
                Location = new Point(224, 4),
                Width = 85,
                DropDownStyle = ComboBoxStyle.DropDown
            };

            var dataBitsLabel = new Label { Text = "Veri biti", Location = new Point(319, 8), AutoSize = true };
            _dataBitsNumeric = new NumericUpDown
            {
                Location = new Point(382, 4),
                Width = 50,
                Minimum = 5,
                Maximum = 8,
                Value = 8
            };

            var parityLabel = new Label { Text = "Parite", Location = new Point(442, 8), AutoSize = true };
            _parityCombo = new ComboBox
            {
                Location = new Point(489, 4),
                Width = 95,
                DropDownStyle = ComboBoxStyle.DropDownList
            };

            var stopBitsLabel = new Label { Text = "Stop biti", Location = new Point(594, 8), AutoSize = true };
            _stopBitsCombo = new ComboBox
            {
                Location = new Point(654, 4),
                Width = 90,
                DropDownStyle = ComboBoxStyle.DropDownList
            };

            _serialPanel.Controls.Add(portLabel);
            _serialPanel.Controls.Add(_portCombo);
            _serialPanel.Controls.Add(_refreshPortsButton);
            _serialPanel.Controls.Add(baudLabel);
            _serialPanel.Controls.Add(_baudCombo);
            _serialPanel.Controls.Add(dataBitsLabel);
            _serialPanel.Controls.Add(_dataBitsNumeric);
            _serialPanel.Controls.Add(parityLabel);
            _serialPanel.Controls.Add(_parityCombo);
            _serialPanel.Controls.Add(stopBitsLabel);
            _serialPanel.Controls.Add(_stopBitsCombo);

            // --- Ethernet satırı ---
            _ethernetPanel = new Panel { Location = new Point(6, 92), Size = new Size(1060, 32) };

            var hostLabel = new Label { Text = "IP / Host", Location = new Point(6, 8), AutoSize = true };
            _hostText = new TextBox
            {
                Location = new Point(69, 4),
                Width = 150
            };

            var tcpPortLabel = new Label { Text = "TCP Port", Location = new Point(234, 8), AutoSize = true };
            _tcpPortNumeric = new NumericUpDown
            {
                Location = new Point(299, 4),
                Width = 80,
                Minimum = 1,
                Maximum = 65535,
                Value = 10001
            };

            var tcpHintLabel = new Label
            {
                Text = "OMNIA Ethernet Card varsayılan TCP portu 10001'dir.",
                Location = new Point(394, 8),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _ethernetPanel.Controls.Add(hostLabel);
            _ethernetPanel.Controls.Add(_hostText);
            _ethernetPanel.Controls.Add(tcpPortLabel);
            _ethernetPanel.Controls.Add(_tcpPortNumeric);
            _ethernetPanel.Controls.Add(tcpHintLabel);

            _connectButton = new Button
            {
                Text = "Bağlan",
                Location = new Point(12, 132),
                Size = new Size(110, 30)
            };
            _disconnectButton = new Button
            {
                Text = "Bağlantıyı Kes",
                Location = new Point(130, 132),
                Size = new Size(120, 30),
                Enabled = false
            };
            _statusLabel = new Label
            {
                Text = "● Bağlı değil",
                Location = new Point(264, 139),
                AutoSize = true,
                ForeColor = Color.Firebrick
            };

            _connectionGroup.Controls.Add(brandLabel);
            _connectionGroup.Controls.Add(_brandCombo);
            _connectionGroup.Controls.Add(transportLabel);
            _connectionGroup.Controls.Add(_transportCombo);
            _connectionGroup.Controls.Add(timeoutLabel);
            _connectionGroup.Controls.Add(_timeoutNumeric);
            _connectionGroup.Controls.Add(_serialPanel);
            _connectionGroup.Controls.Add(_ethernetPanel);
            _connectionGroup.Controls.Add(_connectButton);
            _connectionGroup.Controls.Add(_disconnectButton);
            _connectionGroup.Controls.Add(_statusLabel);

            // ---------------- Komut grubu ----------------
            _commandGroup = new GroupBox
            {
                Text = "Komutlar",
                Dock = DockStyle.Fill,
                Enabled = false,
                Padding = new Padding(6)
            };

            // GroupBox kaydırılabilir değildir; pencere küçültüldüğünde alttaki
            // kontrollerin erişilebilir kalması için araya kaydırmalı panel konur.
            _commandPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true
            };

            _startTestButton = new Button
            {
                Text = "▶  Testi Başlat  (TEST)",
                Location = new Point(14, 24),
                Size = new Size(268, 34),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0)
            };
            _stopTestButton = new Button
            {
                Text = "■  Testi Durdur  (RESET)",
                Location = new Point(14, 62),
                Size = new Size(268, 34),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0)
            };

            var readSectionLabel = new Label
            {
                Text = "Sonuç okuma",
                Location = new Point(14, 104),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _readAllButton = new Button
            {
                Text = "Tüm Sonuçları Oku",
                Location = new Point(14, 122),
                Size = new Size(268, 30)
            };

            var stepLabel = new Label { Text = "Adım no", Location = new Point(14, 162), AutoSize = true };
            _stepNumeric = new NumericUpDown
            {
                Location = new Point(76, 158),
                Width = 70,
                Minimum = -1,
                Maximum = 10000,
                Value = 1
            };
            _readStepButton = new Button
            {
                Text = "Adım Oku",
                Location = new Point(158, 156),
                Size = new Size(124, 28)
            };

            _statusQueryButton = new Button
            {
                Text = "Cihaz Durumunu Sorgula",
                Location = new Point(14, 190),
                Size = new Size(268, 30)
            };

            var rawSectionLabel = new Label
            {
                Text = "Ham komut gönder",
                Location = new Point(14, 220),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            _rawCommandText = new TextBox
            {
                Location = new Point(14, 238),
                Width = 268,
                Font = new Font(FontFamily.GenericMonospace, 9f)
            };

            _expectResponseCheck = new CheckBox
            {
                Text = "Yanıt satırı bekle",
                Location = new Point(14, 264),
                AutoSize = true,
                Checked = true
            };

            _sendRawButton = new Button
            {
                Text = "Gönder",
                Location = new Point(14, 286),
                Size = new Size(268, 28)
            };

            _discardInputButton = new Button
            {
                Text = "Giriş Tamponunu Boşalt",
                Location = new Point(14, 320),
                Size = new Size(268, 28)
            };

            _confirmBeforeTestCheck = new CheckBox
            {
                Text = "TEST öncesi onay iste",
                Location = new Point(14, 352),
                AutoSize = true,
                Checked = true
            };

            _commandPanel.Controls.Add(_startTestButton);
            _commandPanel.Controls.Add(_stopTestButton);
            _commandPanel.Controls.Add(readSectionLabel);
            _commandPanel.Controls.Add(_readAllButton);
            _commandPanel.Controls.Add(stepLabel);
            _commandPanel.Controls.Add(_stepNumeric);
            _commandPanel.Controls.Add(_readStepButton);
            _commandPanel.Controls.Add(_statusQueryButton);
            _commandPanel.Controls.Add(rawSectionLabel);
            _commandPanel.Controls.Add(_rawCommandText);
            _commandPanel.Controls.Add(_expectResponseCheck);
            _commandPanel.Controls.Add(_sendRawButton);
            _commandPanel.Controls.Add(_discardInputButton);
            _commandPanel.Controls.Add(_confirmBeforeTestCheck);
            _commandGroup.Controls.Add(_commandPanel);

            // ---------------- Sonuçlar grubu ----------------
            _resultsGroup = new GroupBox
            {
                Text = "Test Sonuçları",
                Dock = DockStyle.Fill,
                Padding = new Padding(6)
            };

            var resultsLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2
            };
            resultsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            resultsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));

            _resultsGrid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = SystemColors.Window
            };

            _groupStatusLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Grup sonucu: —",
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold)
            };

            resultsLayout.Controls.Add(_resultsGrid, 0, 0);
            resultsLayout.Controls.Add(_groupStatusLabel, 0, 1);
            _resultsGroup.Controls.Add(resultsLayout);

            // ---------------- Log grubu ----------------
            _logGroup = new GroupBox
            {
                Text = "Haberleşme Kaydı",
                Dock = DockStyle.Fill,
                Padding = new Padding(6)
            };

            var logLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2
            };
            logLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            logLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));

            _logBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                Font = new Font(FontFamily.GenericMonospace, 9f),
                BackColor = Color.FromArgb(30, 30, 30),
                ForeColor = Color.Gainsboro,
                WordWrap = false,
                DetectUrls = false
            };

            _logToolbar = new Panel { Dock = DockStyle.Fill };
            _clearLogButton = new Button
            {
                Text = "Kaydı Temizle",
                Location = new Point(0, 3),
                Size = new Size(110, 26)
            };
            _autoScrollCheck = new CheckBox
            {
                Text = "Otomatik kaydır",
                Location = new Point(122, 7),
                AutoSize = true,
                Checked = true
            };
            _logToolbar.Controls.Add(_clearLogButton);
            _logToolbar.Controls.Add(_autoScrollCheck);

            logLayout.Controls.Add(_logBox, 0, 0);
            logLayout.Controls.Add(_logToolbar, 0, 1);
            _logGroup.Controls.Add(logLayout);

            // ---------------- Kök yerleşim ----------------
            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(8)
            };
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 310f));
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 172f));
            _root.RowStyles.Add(new RowStyle(SizeType.Percent, 68f));
            _root.RowStyles.Add(new RowStyle(SizeType.Percent, 32f));

            _root.Controls.Add(_connectionGroup, 0, 0);
            _root.SetColumnSpan(_connectionGroup, 2);
            _root.Controls.Add(_commandGroup, 0, 1);
            _root.Controls.Add(_resultsGroup, 1, 1);
            _root.Controls.Add(_logGroup, 0, 2);
            _root.SetColumnSpan(_logGroup, 2);

            // ---------------- Form ----------------
            AutoScaleDimensions = new SizeF(7f, 15f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1100, 780);
            MinimumSize = new Size(1000, 700);
            Controls.Add(_root);
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Elektriksel Test Cihazı Haberleşme Aracı";

            ResumeLayout(false);
        }
    }
}
