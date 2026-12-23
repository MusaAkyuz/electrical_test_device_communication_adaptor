namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// Bir adımın <see cref="TestStatus"/> değerinin, "adım bitti mi / geçti mi" sorusu için
    /// markadan bağımsız sınıflandırması.
    /// </summary>
    public enum TestStepPhase
    {
        /// <summary>Adım henüz çalışmadı (AİNUO NotTested) veya durumu tanınmadı.</summary>
        NotStarted,

        /// <summary>
        /// Adım çalışıyor (AİNUO Running ve LC testinin G-L / G-N / PH-L / PH-N ölçümleri,
        /// OMNIA Dwell/Delay/Ramp).
        /// </summary>
        InProgress,

        Passed,

        /// <summary>Pass dışındaki her sonuç durumu (Aborted ve InterlockOpen dahil).</summary>
        Failed
    }

    public static class TestStatusExtensions
    {
        /// <remarks>
        /// Unknown, NotStarted sayılır: tanınmayan bir durum adımı bitmiş saydırmaz,
        /// bölüm zaman aşımıyla sonlanır ve ham yanıt RawResponse'ta incelenebilir.
        /// </remarks>
        public static TestStepPhase GetPhase(this TestStatus status)
        {
            switch (status)
            {
                case TestStatus.Unknown:
                case TestStatus.NotTested:
                    return TestStepPhase.NotStarted;

                case TestStatus.Running:
                case TestStatus.Dwelling:
                case TestStatus.Delaying:
                case TestStatus.RampingUp:
                case TestStatus.RampingDown:
                // AİNUO kod 8, 9, 21, 22 (kılavuz Ek B: "For LC test, G-L / G-N / PH-L / PH-N testing"):
                // TC/LC adımı ölçüm yapıyor, sonuç değil. Prob AUTO (G-L, G-N) ise sürenin ilk yarısı
                // G-L, ikinci yarısı G-N ölçülür.
                case TestStatus.LcGroundLiveTest:
                case TestStatus.LcGroundNeutralTest:
                case TestStatus.LcPhaseLiveTest:
                case TestStatus.LcPhaseNeutralTest:
                    return TestStepPhase.InProgress;

                case TestStatus.Pass:
                    return TestStepPhase.Passed;

                default:
                    return TestStepPhase.Failed;
            }
        }
    }
}
