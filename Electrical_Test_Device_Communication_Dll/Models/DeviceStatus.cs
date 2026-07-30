namespace Electrical_Test_Device_Communication_Dll.Models
{
    public class DeviceStatus
    {
        public bool IsConnected { get; set; }
        public bool IsTestRunning { get; set; }

        /// <summary>
        /// *IDN? yanıtından elde edilen ham cihaz kimliği (marka, model, seri no, firmware).
        /// </summary>
        public string DeviceIdentity { get; set; }
    }
}
