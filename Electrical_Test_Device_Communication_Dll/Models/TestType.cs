namespace Electrical_Test_Device_Communication_Dll.Models
{
    public enum TestType
    {
        Unknown,
        Acw,
        Dcw,
        Ir,
        Ground,
        TouchCurrent,

        /// <summary>AİNUO item kodu 5 (LN loop, opsiyonel).</summary>
        LnCircuit,

        Power,

        /// <summary>AİNUO item kodu 7.</summary>
        LowVoltageStart,

        /// <summary>AİNUO item kodu 8.</summary>
        Waiting,

        /// <summary>OMNIA "CONT" — DC Continuity.</summary>
        Continuity,

        /// <summary>OMNIA "RUN" — Functional Run Test (Model 82x6/82x7, opsiyonel).</summary>
        FunctionalRun,

        /// <summary>OMNIA "LCT" — Leakage Current Test (Model 82x6/82x7, opsiyonel).</summary>
        LeakageCurrentTest
    }
}
