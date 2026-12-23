using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Exceptions;
using Electrical_Test_Device_Communication_Dll.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Electrical_Test_Device_Communication_Dll.Execution
{
    /// <summary>
    /// Bir cihaz programını START ile başlatılan bölümler halinde yürütür. Örnek program:
    /// 1, 2, 3, WAIT, 4. İlk RunSegmentAsync(3) çağrısı 1-3. adımları, cihaz WAIT adımında
    /// beklerken bitmiş sayar; ikinci RunSegmentAsync(1) çağrısı TEST'i yeniden gönderip
    /// 4. adımı bekler.
    ///
    /// Cihaz WAIT adımında beklerken "test bitti" demez; bu yüzden bölümün bittiği cihazın
    /// genel durumundan değil, bölüme düşen adımların durumundan anlaşılır:
    /// - Bölümün adımları, Waiting adımları atlandıktan sonra önceki bölümlerin tükettiği
    ///   adımlardan sonraki ilk N adımdır.
    /// - Bir adım kalırsa bölüm hemen biter (Failed) ve cihaza RESET gönderilir.
    /// - N adımın hepsi geçince bölüm biter (Passed).
    /// - Cihaz grup sonucunu bitmiş verip bölüm tamamlanmadıysa program uyuşmuyordur
    ///   (StepCountMismatch).
    ///
    /// Önceki ürünün sonuçları: TEST'ten hemen sonraki sorgu henüz eski sonuçları
    /// döndürebilir. Bu yüzden bir bölüm, cihazın o bölümde çalıştığı (grup sonucu Running
    /// ya da bölümde bitmemiş adım) en az bir kez görülmeden bitmiş sayılmaz.
    ///
    /// Bu sınıf thread-safe değildir; bir cihaz için tek bir runner kullanılmalıdır.
    /// Adaptör komutları kendi içinde sıraya alındığından aynı adaptöre başka yerden
    /// komut gönderilebilir.
    /// </summary>
    public class SegmentedTestRunner
    {
        public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMilliseconds(500);

        /// <summary>Art arda bu kadar sorgu başarısız olursa bölüm CommunicationError ile biter.</summary>
        public const int MaxConsecutiveReadFailures = 3;

        private readonly IDeviceAdapter _adapter;
        private readonly TimeSpan _pollInterval;
        private readonly ILogger<SegmentedTestRunner> _logger;

        public SegmentedTestRunner(IDeviceAdapter adapter, TimeSpan? pollInterval = null, ILogger<SegmentedTestRunner> logger = null)
        {
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            _pollInterval = pollInterval ?? DefaultPollInterval;
            _logger = logger ?? NullLogger<SegmentedTestRunner>.Instance;
        }

        /// <summary>Önceki bölümlerin tükettiği adım sayısı (Waiting hariç).</summary>
        public int ConsumedSteps { get; private set; }

        /// <summary>
        /// true ise bölüm bitince adımlar tek tek (RD n?) yeniden okunur. AİNUO'da TD? adım
        /// başına tek değer verir; çıkış değeri ve geçen süre yalnızca RD n? ile gelir.
        /// </summary>
        public bool ReadStepDetailsOnFinish { get; set; } = true;

        /// <summary>
        /// true ise geçen bölümden sonra da cihaza RESET gönderilir (adım detayları okunduktan
        /// sonra). Tek bölümlü (WAIT'siz) programlarda test bitince cihaz sıfırlansın diye
        /// kullanılır. Bölümlü çalışmada false kalmalıdır: geçen bölümden sonra cihaz WAIT'te
        /// sıradaki bölümü bekler, RESET programı başa sarar. Kalan, zaman aşımına uğrayan ya da
        /// iptal edilen bölümlerde RESET bu ayardan bağımsız her zaman gönderilir.
        /// </summary>
        public bool ResetWhenPassed { get; set; }

        /// <summary>
        /// false ise runner cihaza kendiliğinden hiç RESET göndermez: kalan, zaman aşımına uğrayan,
        /// iptal edilen ya da haberleşme hatasıyla biten bölümlerde, <see cref="ResetWhenPassed"/>
        /// ile geçen bölümlerde ve <see cref="BeginProductAsync"/>'te yalnızca bölüm takibi sıfırlanır.
        /// RESET'i yalnızca <see cref="ResetAsync"/>'i açıkça çağıran gönderir (ör. PLC isteği).
        /// Varsayılan true: önceki davranış.
        /// </summary>
        public bool AutoReset { get; set; } = true;

        /// <summary>
        /// Yeni ürün: bölüm takibini sıfırlar ve <see cref="AutoReset"/> true ise cihaza RESET
        /// gönderir. Her ürünün ilk bölümünden önce çağrılmalıdır.
        /// </summary>
        public Task BeginProductAsync(CancellationToken ct = default)
        {
            if (AutoReset)
            {
                return ResetAsync(ct);
            }

            ConsumedSteps = 0;
            return Task.CompletedTask;
        }

        /// <summary>
        /// Cihaza RESET gönderir (çalışan testi durdurur, cihazdaki sonuçları temizler) ve bölüm
        /// takibini sıfırlar. Test bitince ya da ürün istasyondan ayrılınca (Release) çağrılır.
        /// </summary>
        public async Task ResetAsync(CancellationToken ct = default)
        {
            await _adapter.StopTestAsync(ct).ConfigureAwait(false);
            ConsumedSteps = 0;
        }

        /// <param name="expectedSteps">Bu START ile çalışması beklenen adım sayısı (Waiting hariç).</param>
        /// <param name="timeout">Bölümün en fazla süresi; aşılırsa cihaza RESET gönderilir.</param>
        /// <param name="progress">Her sorgudan sonra Outcome = Running ile bildirilir.</param>
        public async Task<SegmentResult> RunSegmentAsync(
            int expectedSteps,
            TimeSpan timeout,
            IProgress<SegmentResult> progress = null,
            CancellationToken ct = default)
        {
            if (expectedSteps < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(expectedSteps), expectedSteps, "Bölümde en az bir adım beklenmelidir.");
            }

            await _adapter.StartTestAsync(ct).ConfigureAwait(false);

            var stopwatch = Stopwatch.StartNew();
            var observedRunning = false;
            var consecutiveFailures = 0;
            var lastResult = Evaluate(null, expectedSteps);

            while (true)
            {
                ct.ThrowIfCancellationRequested();

                TestResultSet resultSet = null;
                try
                {
                    resultSet = await _adapter.ReadAllResultsAsync(ct).ConfigureAwait(false);
                    consecutiveFailures = 0;
                }
                catch (DeviceCommunicationException ex)
                {
                    consecutiveFailures++;
                    _logger.LogWarning(ex, "Bölüm sorgusu başarısız ({Count}/{Max}).", consecutiveFailures, MaxConsecutiveReadFailures);

                    if (consecutiveFailures >= MaxConsecutiveReadFailures)
                    {
                        return await FinishAsync(lastResult, SegmentOutcome.CommunicationError, true,
                            $"Cihaz art arda {MaxConsecutiveReadFailures} sorguya cevap vermedi: {ex.Message}", ct).ConfigureAwait(false);
                    }
                }

                if (resultSet != null)
                {
                    lastResult = Evaluate(resultSet, expectedSteps);
                    observedRunning |= IsRunning(lastResult);

                    if (observedRunning)
                    {
                        var finished = await TryFinishAsync(lastResult, ct).ConfigureAwait(false);
                        if (finished != null)
                        {
                            return finished;
                        }
                    }

                    progress?.Report(lastResult);
                }

                if (stopwatch.Elapsed >= timeout)
                {
                    return await FinishAsync(lastResult, SegmentOutcome.TimedOut, true,
                        $"Bölüm {timeout.TotalSeconds:0.#} sn içinde bitmedi.", ct).ConfigureAwait(false);
                }

                await Task.Delay(_pollInterval, ct).ConfigureAwait(false);
            }
        }

        private async Task<SegmentResult> TryFinishAsync(SegmentResult result, CancellationToken ct)
        {
            if (result.FailedSteps > 0)
            {
                return await FinishAsync(result, SegmentOutcome.Failed, true, null, ct).ConfigureAwait(false);
            }

            if (result.CompletedSteps == result.ExpectedSteps)
            {
                ConsumedSteps += result.ExpectedSteps;
                return await FinishAsync(result, SegmentOutcome.Passed, ResetWhenPassed, null, ct).ConfigureAwait(false);
            }

            switch (result.GroupStatus)
            {
                case GroupTestStatus.Fail:
                    return await FinishAsync(result, SegmentOutcome.Failed, true, "Cihaz grup sonucunu Fail verdi.", ct).ConfigureAwait(false);

                case GroupTestStatus.Aborted:
                    return await FinishAsync(result, SegmentOutcome.Aborted, true, "Cihaz testi iptal etti.", ct).ConfigureAwait(false);

                case GroupTestStatus.Pass:
                    return await FinishAsync(result, SegmentOutcome.StepCountMismatch, false,
                        $"Cihaz testi bitirdi ama bölümde {result.ExpectedSteps} adım beklenirken {result.CompletedSteps} adım çalıştı.", ct).ConfigureAwait(false);

                default:
                    return null;
            }
        }

        /// <summary>
        /// Sonucu kesinleştirir. Adım detayları RESET'ten ÖNCE okunur; RESET cihazdaki
        /// sonuçları temizleyebilir.
        /// </summary>
        private async Task<SegmentResult> FinishAsync(SegmentResult result, SegmentOutcome outcome, bool reset, string message, CancellationToken ct)
        {
            result.Outcome = outcome;
            result.Message = message;

            if (ReadStepDetailsOnFinish && outcome != SegmentOutcome.CommunicationError)
            {
                result.Steps = await ReadStepDetailsAsync(result.Steps, ct).ConfigureAwait(false);
                result.FailedStep = result.Steps.FirstOrDefault(s => s.Status.GetPhase() == TestStepPhase.Failed);
            }

            if (reset && !AutoReset)
            {
                // Cihaza komut gönderilmez; grup bittiği için sıradaki TEST programın başından başlar.
                ConsumedSteps = 0;
            }
            else if (reset)
            {
                try
                {
                    // RESET program başına sardığı için bölüm takibi de sıfırlanır.
                    await ResetAsync(ct).ConfigureAwait(false);
                }
                catch (DeviceCommunicationException ex)
                {
                    _logger.LogWarning(ex, "Bölüm sonunda RESET gönderilemedi.");
                }
            }

            return result;
        }

        private async Task<IReadOnlyList<TestResult>> ReadStepDetailsAsync(IReadOnlyList<TestResult> steps, CancellationToken ct)
        {
            var detailed = new List<TestResult>(steps.Count);
            foreach (var step in steps)
            {
                try
                {
                    detailed.Add(await _adapter.ReadStepAsync(step.Step, ct).ConfigureAwait(false));
                }
                catch (DeviceCommunicationException ex)
                {
                    _logger.LogWarning(ex, "Adım {Step} detayı okunamadı; özet sonuç kullanılıyor.", step.Step);
                    detailed.Add(step);
                }
            }

            return detailed;
        }

        private SegmentResult Evaluate(TestResultSet resultSet, int expectedSteps)
        {
            var segmentSteps = (resultSet?.Steps ?? Array.Empty<TestResult>())
                .Where(s => s.TestType != TestType.Waiting)
                .Skip(ConsumedSteps)
                .Take(expectedSteps)
                .ToList();

            var failed = segmentSteps.Where(s => s.Status.GetPhase() == TestStepPhase.Failed).ToList();
            var passed = segmentSteps.Count(s => s.Status.GetPhase() == TestStepPhase.Passed);

            return new SegmentResult
            {
                Outcome = SegmentOutcome.Running,
                ExpectedSteps = expectedSteps,
                CompletedSteps = passed + failed.Count,
                PassedSteps = passed,
                FailedSteps = failed.Count,
                Steps = segmentSteps,
                FailedStep = failed.FirstOrDefault(),
                GroupStatus = resultSet?.GroupStatus ?? GroupTestStatus.Unmeasured
            };
        }

        private static bool IsRunning(SegmentResult result)
        {
            return result.GroupStatus == GroupTestStatus.Running
                || result.Steps.Any(s =>
                {
                    var phase = s.Status.GetPhase();
                    return phase == TestStepPhase.InProgress || phase == TestStepPhase.NotStarted;
                });
        }
    }
}
