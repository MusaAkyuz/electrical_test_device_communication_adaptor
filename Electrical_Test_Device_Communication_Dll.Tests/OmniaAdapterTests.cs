using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Adapters;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Models;
using Electrical_Test_Device_Communication_Dll.Tests.Fakes;
using Xunit;

namespace Electrical_Test_Device_Communication_Dll.Tests
{
    /// <summary>
    /// Test verileri, OMNIA2 kullanıcı kılavuzu §7.1 (ACK/NAK handshake) ve §7.4.6
    /// (TD?/RD? yanıt formatı, "01,ACW,Pass,1.24,1.000,0.900,1.0" örneği) içeriğinden
    /// birebir alınmıştır.
    /// </summary>
    public class OmniaAdapterTests
    {
        private const int Ack = 0x06;
        private const int Nak = 0x15;

        private static async Task<OmniaAdapter> CreateConnectedAdapterAsync(FakeTransport transport)
        {
            var adapter = new OmniaAdapter(transport);
            await adapter.ConnectAsync(new DeviceConnectionOptions { PortName = "COM1", BaudRate = 9600 });
            return adapter;
        }

        [Fact]
        public async Task StartTestAsync_SendsTestCommand_WaitsForAck()
        {
            var transport = new FakeTransport();
            transport.EnqueueByte(Ack);
            var adapter = await CreateConnectedAdapterAsync(transport);

            await adapter.StartTestAsync();

            Assert.Contains("TEST\n", transport.WrittenData);
        }

        [Fact]
        public async Task StartTestAsync_Nak_ThrowsDeviceCommunicationException()
        {
            var transport = new FakeTransport();
            transport.EnqueueByte(Nak);
            var adapter = await CreateConnectedAdapterAsync(transport);

            await Assert.ThrowsAsync<DeviceCommunicationException>(() => adapter.StartTestAsync());
        }

        [Fact]
        public async Task StopTestAsync_SendsResetCommand_WaitsForAck()
        {
            var transport = new FakeTransport();
            transport.EnqueueByte(Ack);
            var adapter = await CreateConnectedAdapterAsync(transport);

            await adapter.StopTestAsync();

            Assert.Contains("RESET\n", transport.WrittenData);
        }

        [Fact]
        public async Task ReadStepAsync_ParsesManualExample()
        {
            var transport = new FakeTransport();
            transport.EnqueueByte(Ack);
            transport.EnqueueLine("01,ACW,Pass,1.24,1.000,0.900,1.0");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadStepAsync(1);

            Assert.Equal(1, result.Step);
            Assert.Equal(TestType.Acw, result.TestType);
            Assert.Equal(TestStatus.Pass, result.Status);
            Assert.Equal(1.24, result.MeasuredValue, 2);
        }

        [Theory]
        [InlineData("HI-Limit", TestStatus.FailUpper)]
        [InlineData("LO-Limit", TestStatus.FailLower)]
        [InlineData("Arc-Fail", TestStatus.ArcFailure)]
        [InlineData("Abort", TestStatus.Aborted)]
        [InlineData("Dwell", TestStatus.Dwelling)]
        [InlineData("GND-Fault", TestStatus.LeakageProtection)]
        public async Task ReadStepAsync_MapsStatusString(string rawStatus, TestStatus expected)
        {
            var transport = new FakeTransport();
            transport.EnqueueByte(Ack);
            transport.EnqueueLine($"01,ACW,{rawStatus},1.24,1.000,0.900,1.0");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadStepAsync(1);

            Assert.Equal(expected, result.Status);
        }

        [Fact]
        public async Task ReadAllResultsAsync_UsesStepTotalThenReadsEachStep()
        {
            var transport = new FakeTransport();
            transport.EnqueueByte(Ack);
            transport.EnqueueLine("2"); // ST?
            transport.EnqueueByte(Ack);
            transport.EnqueueLine("01,ACW,Pass,1.24,1.000,0.900,1.0"); // RD 1?
            transport.EnqueueByte(Ack);
            transport.EnqueueLine("02,DCW,HI-Limit,2.10,5000,0,2.0"); // RD 2?
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadAllResultsAsync();

            Assert.Equal(2, result.Steps.Count);
            Assert.Equal(GroupTestStatus.Unmeasured, result.GroupStatus);
            Assert.Equal(TestType.Dcw, result.Steps[1].TestType);
            Assert.Equal(TestStatus.FailUpper, result.Steps[1].Status);
            Assert.Contains("ST?\n", transport.WrittenData);
            Assert.Contains("RD 1?\n", transport.WrittenData);
            Assert.Contains("RD 2?\n", transport.WrittenData);
        }

        [Fact]
        public async Task GetStatusAsync_ReadsIdentity()
        {
            var transport = new FakeTransport();
            transport.EnqueueByte(Ack);
            transport.EnqueueLine("ARI,OMNIA,12345,3.18");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var status = await adapter.GetStatusAsync();

            Assert.True(status.IsConnected);
            Assert.Equal("ARI,OMNIA,12345,3.18", status.DeviceIdentity);
        }

        [Fact]
        public async Task ReadStepAsync_DiscardsInputBeforeSendingCommand()
        {
            var transport = new FakeTransport();
            transport.EnqueueStaleLine("99,IR,Pass,0.0,0,0,0");        // tamponda bekleyen artık yanıt
            transport.EnqueueByte(Ack);
            transport.EnqueueLine("01,ACW,Pass,1.24,1.000,0.900,1.0");
            var adapter = await CreateConnectedAdapterAsync(transport);

            var result = await adapter.ReadStepAsync(1);

            Assert.True(transport.DiscardInputCallCount >= 1);
            Assert.Equal(TestType.Acw, result.TestType);
            Assert.Equal(1, result.Step);
        }

        [Fact]
        public async Task ReadStepAsync_NotConnected_ThrowsDeviceCommunicationException()
        {
            var adapter = new OmniaAdapter(new FakeTransport());

            await Assert.ThrowsAsync<DeviceCommunicationException>(() => adapter.ReadStepAsync(1));
        }
    }
}
