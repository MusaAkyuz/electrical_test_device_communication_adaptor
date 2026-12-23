using System.Collections.Generic;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    public enum SegmentOutcome
    {
        /// <summary>Bölüm sürüyor (yalnızca ilerleme bildirimlerinde görülür).</summary>
        Running,

        /// <summary>Beklenen adımların hepsi bitti ve hepsi geçti.</summary>
        Passed,

        /// <summary>Bölümdeki bir adım kaldı ya da cihaz grup sonucunu Fail verdi.</summary>
        Failed,

        /// <summary>Cihaz testi iptal etti (AİNUO grup sonucu 30).</summary>
        Aborted,

        /// <summary>Bölüm süresi içinde bitmedi; cihaza RESET gönderildi.</summary>
        TimedOut,

        /// <summary>
        /// Cihaz testi bitirdi ama bölüm için beklenen sayıda adım çalışmadı. Cihazdaki
        /// program ile verilen adım sayısı uyuşmuyor demektir.
        /// </summary>
        StepCountMismatch,

        /// <summary>Cihaz art arda sorgulara cevap vermedi; cihaza RESET gönderilmeye çalışıldı.</summary>
        CommunicationError
    }

    /// <summary>
    /// <see cref="Execution.SegmentedTestRunner.RunSegmentAsync"/> sonucu ve ilerleme bildirimi.
    /// Sayılar yalnızca bu bölümün adımlarını kapsar; Waiting adımları sayılmaz.
    /// </summary>
    public class SegmentResult
    {
        public SegmentOutcome Outcome { get; set; }

        public int ExpectedSteps { get; set; }
        public int CompletedSteps { get; set; }
        public int PassedSteps { get; set; }
        public int FailedSteps { get; set; }

        /// <summary>Bölümün adımları (Waiting hariç), cihazın 1 tabanlı adım numaralarıyla.</summary>
        public IReadOnlyList<TestResult> Steps { get; set; }

        /// <summary>İlk kalan adım; kalan adım yoksa null.</summary>
        public TestResult FailedStep { get; set; }

        public GroupTestStatus GroupStatus { get; set; }

        /// <summary>Outcome açıklaması (zaman aşımı, haberleşme hatası vb.); yoksa null.</summary>
        public string Message { get; set; }

        public bool IsFinished => Outcome != SegmentOutcome.Running;

        public bool IsPassed => Outcome == SegmentOutcome.Passed;
    }
}
