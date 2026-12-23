namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// Cihaza özgü ham durum kodları/metinleri bu ortak enum'a eşlenir.
    /// AİNUO AN16 (App. B, tek-adım sonuç kod tablosu) ve OMNIA/OMNIA II (§5.5 Test
    /// Status/Error Messages) manuellerindeki tüm dokümante edilmiş durumları kapsar.
    /// </summary>
    public enum TestStatus
    {
        Unknown,

        /// <summary>AİNUO kod 0.</summary>
        Running,

        /// <summary>OMNIA "Dwell".</summary>
        Dwelling,

        /// <summary>OMNIA "Delay".</summary>
        Delaying,

        /// <summary>OMNIA "Ramp Up".</summary>
        RampingUp,

        /// <summary>OMNIA "Ramp Down".</summary>
        RampingDown,

        /// <summary>AİNUO kod 0xFF (255): henüz test edilmedi.</summary>
        NotTested,

        /// <summary>AİNUO kod 1, OMNIA "Pass".</summary>
        Pass,

        /// <summary>AİNUO kod 2, OMNIA "HI-Limit"/"HI-Lmt T"/"HI-Lmt R"/"Volt-HI"/"Amp-HI"/"Watt-HI"/"PF-HI"/"Leak-HI".</summary>
        FailUpper,

        /// <summary>AİNUO kod 3, OMNIA "LO-Limit"/"LO-Lmt T"/"LO-Lmt R"/"Volt-LO"/"Amp-LO"/"Watt-LO"/"PF-LO"/"Leak-LO".</summary>
        FailLower,

        /// <summary>AİNUO kod 4, OMNIA "Arc-Fail".</summary>
        ArcFailure,

        /// <summary>AİNUO kod 5, OMNIA "GND-Fault".</summary>
        LeakageProtection,

        /// <summary>AİNUO kod 6.</summary>
        HardwareProtection,

        /// <summary>AİNUO kod 7.</summary>
        OpenCircuitProtection,

        /// <summary>AİNUO kod 30, OMNIA "Abort".</summary>
        Aborted,

        /// <summary>AİNUO kod 41, OMNIA "Short"/"Line-OC"/"OCP".</summary>
        OvercurrentShortCircuit,

        /// <summary>AİNUO kod 42.</summary>
        OvershootAlarm,

        /// <summary>AİNUO kod 43.</summary>
        OverloadBreakdown,

        /// <summary>AİNUO kod 45, OMNIA "Breakdown".</summary>
        Breakdown,

        /// <summary>AİNUO kod 48.</summary>
        GroundOverload,

        // AİNUO LC testi (opsiyonel özellik) alt durumları — kod 8-14.
        LcGroundLiveTest,
        LcGroundNeutralTest,
        LcLoadVoltageExceedsUpper,
        LcLoadVoltageExceedsLower,
        LcMdProtection,
        LcCurrentOverload,
        LcOtherState,

        // AİNUO PA testi (opsiyonel özellik) alt durumları — kod 15-20.
        PaVoltageExceedsUpper,
        PaVoltageExceedsLower,
        PaCurrentExceedsUpper,
        PaCurrentExceedsLower,
        PaPowerFactorExceedsUpper,
        PaPowerFactorExceedsLower,

        // AİNUO LC testi alt durumları — kod 21-22.
        LcPhaseLiveTest,
        LcPhaseNeutralTest,

        /// <summary>OMNIA "CONT-Fail".</summary>
        ContinuityFailure,

        /// <summary>OMNIA "Charge-LO".</summary>
        ChargeLow,

        /// <summary>OMNIA "Interlock Open".</summary>
        InterlockOpen,

        /// <summary>OMNIA "Out-Error".</summary>
        OutputError,

        /// <summary>OMNIA "OTP-Fail" (güç amplifikatörü aşırı ısınma).</summary>
        OverTemperatureProtection,

        /// <summary>OMNIA "A-SHDN".</summary>
        AmplifierShutdown,

        /// <summary>OMNIA "Fatal Error" (9001-9004) — cihazın servise gönderilmesi gerekir.</summary>
        FatalError,

        /// <summary>OMNIA "Neutral-V".</summary>
        NeutralVoltage,

        /// <summary>
        /// AİNUO: kılavuzun adım sonuç kodu tablosunda (Ek B) olmayan bir kod geldi. Tabloda
        /// "devam ediyor" (0, 8, 9, 21, 22) ya da "geçti" (1) sayılanlar dışındaki her kod
        /// kaldı demektir; tanınmayan kod da kaldı sayılır.
        /// </summary>
        UnrecognizedCode
    }
}
