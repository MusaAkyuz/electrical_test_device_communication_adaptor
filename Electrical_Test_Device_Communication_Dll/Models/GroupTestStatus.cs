namespace Electrical_Test_Device_Communication_Dll.Models
{
    /// <summary>
    /// AİNUO TD? yanıtındaki son elemanın (tüm adımların ortak sonucu) taşıdığı
    /// kod kümesi. Adım bazlı TestStatus'tan ayrı bir kavramdır.
    /// </summary>
    public enum GroupTestStatus
    {
        /// <summary>-1: Henüz ölçülmedi.</summary>
        Unmeasured,

        /// <summary>0: Test sürüyor.</summary>
        Running,

        /// <summary>1: Grup içindeki tüm adımlar geçti.</summary>
        Pass,

        /// <summary>2: Grup içinde en az bir adım kaldı.</summary>
        Fail,

        /// <summary>30: Test iptal edildi.</summary>
        Aborted
    }
}
