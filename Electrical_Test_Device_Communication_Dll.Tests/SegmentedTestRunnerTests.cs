using System;
using System.Linq;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Adapters;
using Electrical_Test_Device_Communication_Dll.Execution;
using Electrical_Test_Device_Communication_Dll.Models;
using Electrical_Test_Device_Communication_Dll.Tests.Fakes;
using Xunit;

namespace Electrical_Test_Device_Communication_Dll.Tests
{
    /// <summary>
    /// Örnek program: GB, DCW, DCW, WAIT, TCT. 1. bölüm 3 adım (GB, DCW, DCW), cihaz WAIT'te
    /// bekler; 2. bölüm 1 adım (TCT). Yanıtlar AN16 TD?/RD formatındadır (adım 0 tabanlı).
    /// </summary>
    public class SegmentedTestRunnerTests
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private static async Task<(SegmentedTestRunner Runner, FakeTransport Transport)> CreateAsync(bool readDetails = false)
        {
            var transport = new FakeTransport();
            var adapter = new AinuoAdapter(transport);
            await adapter.ConnectAsync(new SerialConnectionOptions { PortName = "COM1" });

            var runner = new SegmentedTestRunner(adapter, TimeSpan.Zero) { ReadStepDetailsOnFinish = readDetails };
            return (runner, transport);
        }

        private static int CountWrites(FakeTransport transport, string command)
            => transport.WrittenData.Count(d => d == command + "\r\n");

        [Fact]
        public async Task TwoSegments_WaitStepIsSkipped_EachSegmentFinishesOnItsOwnSteps()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;1,0.0uA,255;1,0.0uA,255;8,0.0s,255;4,0.0mA,255;0");
            transport.EnqueueLine("TD? 3,50mO,1;1,1.0uA,1;1,1.2uA,1;8,0.0s,0;4,0.0mA,255;0");

            var first = await runner.RunSegmentAsync(3, Timeout);

            Assert.Equal(SegmentOutcome.Passed, first.Outcome);
            Assert.Equal(3, first.PassedSteps);
            Assert.Equal(new[] { 1, 2, 3 }, first.Steps.Select(s => s.Step));
            Assert.Equal(3, runner.ConsumedSteps);

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,50mO,1;1,1.0uA,1;1,1.2uA,1;8,0.0s,1;4,0.0mA,0;0");
            transport.EnqueueLine("TD? 3,50mO,1;1,1.0uA,1;1,1.2uA,1;8,0.0s,1;4,0.12mA,1;1");

            var second = await runner.RunSegmentAsync(1, Timeout);

            Assert.Equal(SegmentOutcome.Passed, second.Outcome);
            var step = Assert.Single(second.Steps);
            Assert.Equal(5, step.Step);
            Assert.Equal(TestType.TouchCurrent, step.TestType);
            Assert.Equal(0, CountWrites(transport, "RESET"));
        }

        [Fact]
        public async Task FirstFailedStep_EndsSegmentImmediately_AndResetsDevice()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,50mO,1;1,0.0uA,0;1,0.0uA,255;0");
            transport.EnqueueLine("TD? 3,50mO,1;1,>20uA,2;1,0.0uA,255;0");
            transport.EnqueueLine("RESET");

            var result = await runner.RunSegmentAsync(3, Timeout);

            Assert.Equal(SegmentOutcome.Failed, result.Outcome);
            Assert.Equal(2, result.FailedStep.Step);
            Assert.Equal(TestStatus.FailUpper, result.FailedStep.Status);
            Assert.Equal(1, result.PassedSteps);
            Assert.Equal(1, CountWrites(transport, "RESET"));
            Assert.Equal(0, runner.ConsumedSteps);
        }

        /// <summary>
        /// TEST'ten hemen sonraki sorgu önceki ürünün bitmiş sonucunu döndürse bile bölüm
        /// bitmiş sayılmamalı; cihazın çalıştığı görülene kadar beklenir.
        /// </summary>
        [Fact]
        public async Task PreviousProductResults_BeforeRunningIsObserved_AreIgnored()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,50mO,1;1,1.0uA,1;1,1.1uA,1;1");    // eski ürün: hepsi bitmiş
            transport.EnqueueLine("TD? 3,0.0mO,0;1,0.0uA,255;1,0.0uA,255;0");
            transport.EnqueueLine("TD? 3,48mO,1;1,1.3uA,1;1,1.0uA,1;1");

            var result = await runner.RunSegmentAsync(3, Timeout);

            Assert.Equal(SegmentOutcome.Passed, result.Outcome);
            Assert.Equal(3, CountWrites(transport, "TD?"));
            Assert.Equal(48, result.Steps[0].MeasuredValue, 1);
        }

        [Fact]
        public async Task DeviceFinishedWithFewerSteps_ReturnsStepCountMismatch()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;1,0.0uA,255;0");
            transport.EnqueueLine("TD? 3,50mO,1;1,1.0uA,1;1");

            var result = await runner.RunSegmentAsync(3, Timeout);

            Assert.Equal(SegmentOutcome.StepCountMismatch, result.Outcome);
            Assert.Equal(2, result.CompletedSteps);
            Assert.Equal(0, CountWrites(transport, "RESET"));
        }

        [Fact]
        public async Task SegmentNotFinishedInTime_ReturnsTimedOut_AndResetsDevice()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;1,0.0uA,255;0");
            transport.EnqueueLine("RESET");

            var result = await runner.RunSegmentAsync(2, TimeSpan.Zero);

            Assert.Equal(SegmentOutcome.TimedOut, result.Outcome);
            Assert.Equal(1, CountWrites(transport, "RESET"));
        }

        [Fact]
        public async Task DeviceStopsAnswering_ReturnsCommunicationError()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");

            var result = await runner.RunSegmentAsync(2, Timeout);

            Assert.Equal(SegmentOutcome.CommunicationError, result.Outcome);
            Assert.Equal(SegmentedTestRunner.MaxConsecutiveReadFailures, CountWrites(transport, "TD?"));
        }

        [Fact]
        public async Task FinishedSegment_ReadsStepDetailsWithRd_BeforeReset()
        {
            var (runner, transport) = await CreateAsync(readDetails: true);

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;1,0.0uA,255;0");
            transport.EnqueueLine("TD? 3,50mO,1;1,>20uA,2;1");
            transport.EnqueueLine("RD 0,3,1,1.0s,25.0A,50mO");
            transport.EnqueueLine("RD 1,1,2,0.6s,1.50kV,>20uA");
            transport.EnqueueLine("RESET");

            var result = await runner.RunSegmentAsync(2, Timeout);

            Assert.Equal(SegmentOutcome.Failed, result.Outcome);
            Assert.Equal(25.0, result.Steps[0].OutputValue.Value, 1);
            Assert.Equal(TimeSpan.FromSeconds(1.0), result.Steps[0].ElapsedTime);
            Assert.Equal(2, result.FailedStep.Step);
            Assert.Equal(1.50, result.FailedStep.OutputValue.Value, 2);

            var resetIndex = transport.WrittenData.IndexOf("RESET\r\n");
            Assert.True(resetIndex > transport.WrittenData.IndexOf("RD 1?\r\n"));
        }

        [Fact]
        public async Task PassedSegment_WithResetWhenPassed_ResetsDeviceAfterReadingDetails()
        {
            var (runner, transport) = await CreateAsync(readDetails: true);
            runner.ResetWhenPassed = true;

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;0");
            transport.EnqueueLine("TD? 3,50mO,1;1");
            transport.EnqueueLine("RD 0,3,1,1.0s,25.0A,50mO");
            transport.EnqueueLine("RESET");

            var result = await runner.RunSegmentAsync(1, Timeout);

            Assert.Equal(SegmentOutcome.Passed, result.Outcome);
            Assert.Equal(1, CountWrites(transport, "RESET"));
            Assert.True(transport.WrittenData.IndexOf("RESET\r\n") > transport.WrittenData.IndexOf("RD 0?\r\n"));
            Assert.Equal(0, runner.ConsumedSteps);
        }

        [Fact]
        public async Task Reset_SendsReset_AndClearsConsumedSteps()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;0");
            transport.EnqueueLine("TD? 3,50mO,1;1");
            await runner.RunSegmentAsync(1, Timeout);
            Assert.Equal(1, runner.ConsumedSteps);
            Assert.Equal(0, CountWrites(transport, "RESET"));

            transport.EnqueueLine("RESET");
            await runner.ResetAsync();

            Assert.Equal(0, runner.ConsumedSteps);
            Assert.Equal(1, CountWrites(transport, "RESET"));
        }

        [Fact]
        public async Task BeginProduct_SendsReset_AndClearsConsumedSteps()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;0");
            transport.EnqueueLine("TD? 3,50mO,1;1");
            await runner.RunSegmentAsync(1, Timeout);
            Assert.Equal(1, runner.ConsumedSteps);

            transport.EnqueueLine("RESET");
            await runner.BeginProductAsync();

            Assert.Equal(0, runner.ConsumedSteps);
            Assert.Equal(1, CountWrites(transport, "RESET"));
        }

        [Fact]
        public async Task AutoResetOff_FailedSegment_DoesNotSendReset()
        {
            var (runner, transport) = await CreateAsync();
            runner.AutoReset = false;

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,50mO,1;1,0.0uA,0;1,0.0uA,255;0");
            transport.EnqueueLine("TD? 3,50mO,1;1,>20uA,2;1,0.0uA,255;0");

            var result = await runner.RunSegmentAsync(3, Timeout);

            Assert.Equal(SegmentOutcome.Failed, result.Outcome);
            Assert.Equal(0, CountWrites(transport, "RESET"));
            Assert.Equal(0, runner.ConsumedSteps);
        }

        [Fact]
        public async Task AutoResetOff_TimedOutAndPassedWithResetWhenPassed_DoNotSendReset()
        {
            var (runner, transport) = await CreateAsync();
            runner.AutoReset = false;
            runner.ResetWhenPassed = true;

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;1,0.0uA,255;0");
            var timedOut = await runner.RunSegmentAsync(2, TimeSpan.Zero);

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;0");
            transport.EnqueueLine("TD? 3,50mO,1;1");
            var passed = await runner.RunSegmentAsync(1, Timeout);

            Assert.Equal(SegmentOutcome.TimedOut, timedOut.Outcome);
            Assert.Equal(SegmentOutcome.Passed, passed.Outcome);
            Assert.Equal(0, CountWrites(transport, "RESET"));
        }

        [Fact]
        public async Task AutoResetOff_BeginProduct_ClearsTrackingWithoutReset_ButResetAsyncStillSends()
        {
            var (runner, transport) = await CreateAsync();
            runner.AutoReset = false;

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,0.0mO,0;1,0.0uA,255;0");
            transport.EnqueueLine("TD? 3,50mO,1;1,0.0uA,255;0");
            await runner.RunSegmentAsync(1, Timeout);
            Assert.Equal(1, runner.ConsumedSteps);

            await runner.BeginProductAsync();
            Assert.Equal(0, runner.ConsumedSteps);
            Assert.Equal(0, CountWrites(transport, "RESET"));

            transport.EnqueueLine("RESET");
            await runner.ResetAsync();
            Assert.Equal(1, CountWrites(transport, "RESET"));
        }

        /// <summary>
        /// TC adımı prob AUTO (G-L, G-N) iken önce 8 (G-L testing), sonra 9 (G-N testing) döner;
        /// bunlar sonuç değil ölçüm durumudur. Adım 1 (Qualified) olana kadar beklenmelidir.
        /// </summary>
        [Fact]
        public async Task TouchCurrent_GlThenGnTesting_IsWaitedUntilQualified()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,50mO,1;4,0.0uA,8;0");
            transport.EnqueueLine("TD? 3,50mO,1;4,0.10mA,9;0");
            transport.EnqueueLine("TD? 3,50mO,1;4,0.12mA,1;1");

            var result = await runner.RunSegmentAsync(2, Timeout);

            Assert.Equal(SegmentOutcome.Passed, result.Outcome);
            Assert.Equal(2, result.PassedSteps);
            Assert.Null(result.FailedStep);
        }

        [Fact]
        public async Task TouchCurrent_GnTestingThenFail_EndsAsFailed()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,50mO,1;4,0.10mA,9;0");
            transport.EnqueueLine("TD? 3,50mO,1;4,>1mA,2;2");
            transport.EnqueueLine("RESET");

            var result = await runner.RunSegmentAsync(2, Timeout);

            Assert.Equal(SegmentOutcome.Failed, result.Outcome);
            Assert.Equal(2, result.FailedStep.Step);
            Assert.Equal(TestStatus.FailUpper, result.FailedStep.Status);
        }

        [Fact]
        public async Task StepAborted_EndsImmediately()
        {
            var (runner, transport) = await CreateAsync();

            transport.EnqueueLine("TEST");
            transport.EnqueueLine("TD? 3,50mO,1;4,0.10mA,9;1,0.0uA,255;0");
            transport.EnqueueLine("TD? 3,50mO,1;4,0.10mA,30;1,0.0uA,255;30");
            transport.EnqueueLine("RESET");

            var result = await runner.RunSegmentAsync(3, Timeout);

            Assert.Equal(SegmentOutcome.Failed, result.Outcome);
            Assert.Equal(TestStatus.Aborted, result.FailedStep.Status);
        }

        [Theory]
        [InlineData(TestStatus.LcGroundLiveTest, TestStepPhase.InProgress)]
        [InlineData(TestStatus.LcGroundNeutralTest, TestStepPhase.InProgress)]
        [InlineData(TestStatus.LcPhaseLiveTest, TestStepPhase.InProgress)]
        [InlineData(TestStatus.LcPhaseNeutralTest, TestStepPhase.InProgress)]
        [InlineData(TestStatus.LcOtherState, TestStepPhase.Failed)]
        [InlineData(TestStatus.UnrecognizedCode, TestStepPhase.Failed)]
        [InlineData(TestStatus.NotTested, TestStepPhase.NotStarted)]
        [InlineData(TestStatus.Unknown, TestStepPhase.NotStarted)]
        [InlineData(TestStatus.Running, TestStepPhase.InProgress)]
        [InlineData(TestStatus.Dwelling, TestStepPhase.InProgress)]
        [InlineData(TestStatus.RampingDown, TestStepPhase.InProgress)]
        [InlineData(TestStatus.Pass, TestStepPhase.Passed)]
        [InlineData(TestStatus.Aborted, TestStepPhase.Failed)]
        [InlineData(TestStatus.InterlockOpen, TestStepPhase.Failed)]
        [InlineData(TestStatus.FailLower, TestStepPhase.Failed)]
        public void GetPhase_ClassifiesStatus(TestStatus status, TestStepPhase expected)
        {
            Assert.Equal(expected, status.GetPhase());
        }
    }
}
