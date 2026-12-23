using System;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// Cihaza özgü ham sonuçların normalize edildiği ortak sonuç modeli.
    /// Cihaza özgü ham kodlar bu tipin dışına sızmamalıdır.
    /// </summary>
    public class TestResult
    {
        public int Step { get; set; }
        public TestType TestType { get; set; }
        public TestStatus Status { get; set; }
        public double MeasuredValue { get; set; }
        public string Unit { get; set; }
        public double? OutputValue { get; set; }

        /// <summary>OutputValue'nun cihazın verdiği birimi (örn. "kV", "A"); bilinmiyorsa null.</summary>
        public string OutputUnit { get; set; }

        public TimeSpan? ElapsedTime { get; set; }

        /// <summary>
        /// Cihazdan gelen ham yanıt. Parse hatası sonrası teşhis için her zaman doldurulmalı.
        /// </summary>
        public string RawResponse { get; set; }
    }
}
