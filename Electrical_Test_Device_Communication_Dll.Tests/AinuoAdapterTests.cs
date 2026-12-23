using System;
using System.Linq;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Adapters;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Models;
using Electrical_Test_Device_Communication_Dll.Tests.Fakes;
using Xunit;

namespace Electrical_Test_Device_Communication_Dll.Tests
{
    /// <summary>
    /// Test verileri, AN16 Series Intelligent Safety Analyzer kullanıcı kılavuzu
    /// Appendix B (Protocol) içindeki örnek yanıtlardan birebir alınmıştır.
    /// </summary>
    public class AinuoAdapterTests
    {
        private static async Task<AinuoAdapter> CreateConnectedAdapterAsync(FakeTransport transport)
        {
            var adapter = new AinuoAdapter(transport);
            await adapter.ConnectAsync(new SerialConnectionOptions { PortName = "COM1" });
            return adapter;
        }

        [Fact]
        public async Task ReadAllResultsAsync_ParsesManualExample_ReturnsFiveStepsAndGroupFail()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("TD? 3,>6.40V, 7;0,>40mA,2;2,26.10MO,3;4,0.0A,1;6,0.000W,1;2");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadAllResultsAsync();

            Assert.Equal(5, result.Steps.Count);
            Assert.Equal(GroupTestStatus.Fail, result.GroupStatus);

            // Adım numaraları 1'den başlar.
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, result.Steps.Select(s => s.Step));

            Assert.Equal(TestType.Ground, result.Steps[0].TestType);
            Assert.Equal(TestStatus.OpenCircuitProtection, result.Steps[0].Status);
            Assert.Equal(6.40, result.Steps[0].MeasuredValue, 2);
            Assert.Equal("V", result.Steps[0].Unit);

            Assert.Equal(TestType.Acw, result.Steps[1].TestType);
            Assert.Equal(TestStatus.FailUpper, result.Steps[1].Status);
            Assert.Equal(40, result.Steps[1].MeasuredValue, 2);
            Assert.Equal("mA", result.Steps[1].Unit);

            Assert.Equal(TestType.Ir, result.Steps[2].TestType);
            Assert.Equal(TestStatus.FailLower, result.Steps[2].Status);

            Assert.Equal(TestType.TouchCurrent, result.Steps[3].TestType);
            Assert.Equal(TestStatus.Pass, result.Steps[3].Status);

            Assert.Equal(TestType.Power, result.Steps[4].TestType);
            Assert.Equal(TestStatus.Pass, result.Steps[4].Status);
        }

        /// <summary>
        /// Kılavuz: "RD 1,0,2,..." = 2. adım. Cihaz 0 tabanlı, adaptör 1 tabanlı.
        /// </summary>
        [Fact]
        public async Task ReadStepAsync_ParsesUnparallelManualExample()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("RD 1,0, 2,0.0s, 4.12kV, >40mA");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadStepAsync(2);

            Assert.Contains("RD 1?\r\n", transport.WrittenData);
            Assert.Equal(2, result.Step);
            Assert.Equal(TestType.Acw, result.TestType);
            Assert.Equal(TestStatus.FailUpper, result.Status);
            Assert.Equal(TimeSpan.Zero, result.ElapsedTime);
            Assert.Equal(4.12, result.OutputValue.Value, 2);
            Assert.Equal("kV", result.OutputUnit);
            Assert.Equal(40, result.MeasuredValue, 2);
            Assert.Equal("mA", result.Unit);
        }

        [Theory]
        [InlineData(0, TestStatus.Running)]
        [InlineData(1, TestStatus.Pass)]
        [InlineData(4, TestStatus.ArcFailure)]
        [InlineData(30, TestStatus.Aborted)]
        [InlineData(41, TestStatus.OvercurrentShortCircuit)]
        [InlineData(48, TestStatus.GroundOverload)]
        [InlineData(255, TestStatus.NotTested)]
        public async Task ReadStepAsync_MapsConclusionCode(int conclusionCode, TestStatus expected)
        {
            var transport = new FakeTransport();
            transport.EnqueueLine($"RD 0,0,{conclusionCode},0.0s,0V,0A");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadStepAsync(1);

            Assert.Equal(expected, result.Status);
        }

        [Fact]
        public async Task ReadStepAsync_StepNumberBelowOne_ThrowsArgumentOutOfRange()
        {
            var adapter = await CreateConnectedAdapterAsync(new FakeTransport());

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => adapter.ReadStepAsync(0));
        }

        [Fact]
        public async Task StartTestAsync_SendsTestCommand_AndVerifiesEcho()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("TEST");
            var adapter = await CreateConnectedAdapterAsync(transport);

            await adapter.StartTestAsync();

            Assert.Contains("TEST\r\n", transport.WrittenData);
        }

        [Fact]
        public async Task StartTestAsync_UnexpectedEcho_ThrowsDeviceCommunicationException()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("ERROR");
            var adapter = await CreateConnectedAdapterAsync(transport);

            await Assert.ThrowsAsync<DeviceCommunicationException>(() => adapter.StartTestAsync());
        }

        [Fact]
        public async Task StopTestAsync_SendsResetCommand_AndVerifiesEcho()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("RESET");
            var adapter = await CreateConnectedAdapterAsync(transport);

            await adapter.StopTestAsync();

            Assert.Contains("RESET\r\n", transport.WrittenData);
        }

        /// <summary>
        /// Kılavuz Ek B adım sonuç kodu tablosu: 0, 8, 9, 21, 22 devam ediyor; 1 geçti; 0xFF ve
        /// sahada görülen -1 henüz test edilmedi; tablodaki diğerleri ve tabloda olmayan kodlar kaldı.
        /// </summary>
        [Theory]
        [InlineData(255, TestStepPhase.NotStarted)]
        [InlineData(-1, TestStepPhase.NotStarted)]
        [InlineData(0, TestStepPhase.InProgress)]
        [InlineData(8, TestStepPhase.InProgress)]
        [InlineData(9, TestStepPhase.InProgress)]
        [InlineData(21, TestStepPhase.InProgress)]
        [InlineData(22, TestStepPhase.InProgress)]
        [InlineData(1, TestStepPhase.Passed)]
        [InlineData(2, TestStepPhase.Failed)]
        [InlineData(7, TestStepPhase.Failed)]
        [InlineData(10, TestStepPhase.Failed)]
        [InlineData(14, TestStepPhase.Failed)]
        [InlineData(20, TestStepPhase.Failed)]
        [InlineData(30, TestStepPhase.Failed)]
        [InlineData(41, TestStepPhase.Failed)]
        [InlineData(48, TestStepPhase.Failed)]
        [InlineData(25, TestStepPhase.Failed)]
        [InlineData(44, TestStepPhase.Failed)]
        public async Task ConclusionCode_IsClassifiedAsInManualTable(int code, TestStepPhase expected)
        {
            var transport = new FakeTransport();
            transport.EnqueueLine($"TD? 4,0.10mA,{code};0");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadAllResultsAsync();

            Assert.Equal(expected, Assert.Single(result.Steps).Status.GetPhase());
        }

        [Fact]
        public async Task ConnectAsync_TcpOptions_ThrowsNotSupportedException()
        {
            var transport = new FakeTransport();
            var adapter = new AinuoAdapter(transport);

            await Assert.ThrowsAsync<NotSupportedException>(
                () => adapter.ConnectAsync(new TcpConnectionOptions { Host = "192.168.1.10" }));
            Assert.False(transport.IsOpen);
        }

        [Fact]
        public async Task ReadAllResultsAsync_NotConnected_ThrowsDeviceCommunicationException()
        {
            var adapter = new AinuoAdapter(new FakeTransport());

            await Assert.ThrowsAsync<DeviceCommunicationException>(() => adapter.ReadAllResultsAsync());
        }

        [Fact]
        public async Task ReadAllResultsAsync_DiscardsInputBeforeQuerying()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("TD? 4,0.0A,1;1");
            var adapter = await CreateConnectedAdapterAsync(transport);

            await adapter.ReadAllResultsAsync();

            Assert.True(transport.DiscardInputCallCount >= 1);
        }

        /// <summary>
        /// Önceki testin otomatik upload mesajı gibi tamponda bekleyen artık satır,
        /// sorgu gönderilmeden önce atılmalı; aksi halde her sorgu bir öncekinin
        /// yanıtını okur ve kayma kalıcı hale gelir.
        /// </summary>
        [Fact]
        public async Task ReadAllResultsAsync_StaleBufferedLine_IsNotReturnedAsResponse()
        {
            var transport = new FakeTransport();
            transport.EnqueueStaleLine("TD? 0,>40mA,2;2");            // eski, bitmiş testin sonucu
            transport.EnqueueLine("TD? 4,0.0A,1;6,0.000W,1;1");        // güncel sorgunun yanıtı
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadAllResultsAsync();

            Assert.Equal(GroupTestStatus.Pass, result.GroupStatus);
            Assert.Equal(2, result.Steps.Count);
            Assert.Equal(TestType.TouchCurrent, result.Steps[0].TestType);
        }

        /// <summary>
        /// Tampon boşaltıldıktan SONRA gelen ilgisiz satır (echo, cihaz mesajı) önekten
        /// ayırt edilip atlanmalı.
        /// </summary>
        [Fact]
        public async Task ReadAllResultsAsync_SkipsLinesNotMatchingExpectedPrefix()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("ENTER-TEST");                       // tüketilmemiş echo
            transport.EnqueueLine("TD? 4,0.0A,1;1");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadAllResultsAsync();

            Assert.Equal(GroupTestStatus.Pass, result.GroupStatus);
            Assert.Single(result.Steps);
        }

        [Fact]
        public async Task ReadStepAsync_SkipsTdResponseAndReturnsRdResponse()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("TD? 0,>40mA,2;2");                  // yanlış komutun yanıtı
            transport.EnqueueLine("RD 1,0, 2,0.0s, 4.12kV, >40mA");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadStepAsync(2);

            Assert.Equal(TestType.Acw, result.TestType);
            Assert.Equal(TestStatus.FailUpper, result.Status);
        }

        [Fact]
        public async Task ReadAllResultsAsync_NoMatchingLineArrives_ThrowsDeviceCommunicationException()
        {
            var transport = new FakeTransport();
            for (var i = 0; i < 8; i++)
            {
                transport.EnqueueLine("ENTER-TEST");
            }

            var adapter = await CreateConnectedAdapterAsync(transport);

            await Assert.ThrowsAsync<DeviceCommunicationException>(() => adapter.ReadAllResultsAsync());
        }

        [Fact]
        public async Task GetStatusAsync_ReflectsConnectionAndRunningState()
        {
            var transport = new FakeTransport();
            transport.EnqueueLine("TEST");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var beforeStart = await adapter.GetStatusAsync();
            Assert.True(beforeStart.IsConnected);
            Assert.False(beforeStart.IsTestRunning);

            await adapter.StartTestAsync();

            var afterStart = await adapter.GetStatusAsync();
            Assert.True(afterStart.IsTestRunning);
        }
    }
}
