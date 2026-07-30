using System.Collections.Generic;

namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// ReadAllResultsAsync'in dönüş tipi: adım sonuçları + (varsa) cihazın verdiği
    /// ortak grup sonucu. Grup sonucu kavramı sadece AİNUO'da native olarak mevcuttur;
    /// OMNIA'da <see cref="GroupTestStatus.Unmeasured"/> olarak bırakılır (bkz. adaptör
    /// içi açıklama).
    /// </summary>
    public class TestResultSet
    {
        public IReadOnlyList<TestResult> Steps { get; set; }
        public GroupTestStatus GroupStatus { get; set; }
    }
}
